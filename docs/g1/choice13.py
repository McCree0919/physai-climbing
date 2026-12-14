"""G1-13D single-decision contextual bandit, with two measured outcomes per start.

The runner must prove the frozen executor on both branches before fitting, split
layout families first, and supply train-only rewards from paired physical runs
(1 = verified success, 0 = failure). Never infer a reward from geometry, train
on evaluation data or feed route IDs, rollout states or validity flags to score.
This module has no simulator access and controls only the initial lane choice.

Fit a shared logistic action-value model by minibatch SGD on both binary outcomes.
Each step samples at most 16 paired starts. Use the final weights, no early
stopping or model selection. A step is one gradient update, not a physics tick.
score returns policy probabilities, not calibrated probabilities of success.
"""
import numpy as np


SEEDS = (17, 83)
STEPS = 512
BATCH = 16
LR = .15
L2 = .002
VERSION = 'g1-13d-paired-logistic-v1'
OBS = ('local_mid_y', 'd', 'lower_lo_y', 'lower_hi_y', 'upper_x', 'upper_lo_y',
       'upper_hi_y', 'goal_mid_y', 'goal_halfwidth', 'pelvis_z', 'foot_load_L_N',
       'foot_load_R_N', 'locked_L', 'locked_R')
FEATURES = ('bias', 'start_offset', 'lower_offset', 'upper_offset', 'goal_offset',
            'lower_x', 'upper_x', 'lower_width', 'upper_width', 'goal_halfwidth',
            'pelvis_z', 'foot_load', 'locked_count', 'foot_balance_y', 'lock_balance_y')


def _observations(obs, batch=False):
    x = np.asarray(obs, dtype=np.float64)
    if x.ndim != (3 if batch else 2) or x.shape[-2:] != (2, len(OBS)) or not x.size:
        raise ValueError('Expected (n,2,14) for training or (2,14) for inference')
    if not np.isfinite(x).all() or not np.isin(x[..., 12:], (0., 1.)).all():
        raise ValueError('Expected finite observations and binary hand locks')
    if not np.array_equal(x[..., 0, 1:], x[..., 1, 1:]):
        raise ValueError('Both actions must share the same pre-action observation')
    if np.any(x[..., 0, 0] == x[..., 1, 0]):
        raise ValueError('Expected two distinct lateral targets')
    return x


def _features(x):
    # Fixed SI scales. Reflection of the robot and boxes preserves all features.
    # The learner sees continuous displacements, never a palm span or edge test.
    y, d, lo, hi, ux, ulo, uhi, goal, half, z, fl, fr, ll, lr = np.moveaxis(x, -1, 0)
    return np.stack((
        np.ones_like(y), abs(y)/.25, abs(y-(lo+hi)/2)/.25,
        abs(y-(ulo+uhi)/2)/.25, abs(y-goal)/.25, d, ux, hi-lo, uhi-ulo,
        half, z, (fl+fr)/400., ll+lr, y/.25*(fl-fr)/400., y/.25*(ll-lr),
    ), axis=-1)


def _training_data(obs, rewards):
    x = _observations(obs, batch=True)
    r = np.asarray(rewards, dtype=np.float64)
    if r.shape != x.shape[:2] or not np.isin(r, (0., 1.)).all():
        raise ValueError('Require two measured binary outcomes per training start')
    return _features(x), r


def _logits(features, weights):
    return (features * weights).sum(axis=-1)


def fit(obs, rewards, seed):
    """Return the final checkpoint as JSON data. No simulator or file operations."""
    if seed not in SEEDS:
        raise ValueError('Use the preregistered seeds 17 and 83')
    x, r = _training_data(obs, rewards)
    rng = np.random.default_rng(int(seed))
    w = rng.normal(0., .01, len(FEATURES))
    batch = min(len(x), BATCH)
    history = []
    for step in range(STEPS+1):
        if step % 64 == 0 or step == STEPS:
            z = _logits(x, w)
            loss = (np.logaddexp(0., z) - r*z).mean(axis=1).mean()
            history.append(dict(step=step, train_bce=float(loss)))
        if step == STEPS:
            break
        idx = rng.choice(len(x), batch, replace=False)
        xb = x[idx]
        p = np.exp(-np.logaddexp(0., -_logits(xb, w)))
        # Reduce the two candidates together before averaging across starts.
        grad = (xb * (p-r[idx])[..., None]).mean(axis=1).mean(axis=0)
        grad[1:] += L2*w[1:]
        w -= LR*grad
        if not np.isfinite(w).all():
            raise FloatingPointError('Non-finite policy weights')
    return dict(version=VERSION, seed=int(seed), steps=STEPS, batch_size=batch,
                learning_rate=LR, l2=L2, contexts=len(x), physical_outcomes=r.size,
                successes=int(r.sum()), mixed_outcome_contexts=int((r[:, 0] != r[:, 1]).sum()),
                observations=list(OBS), features=list(FEATURES), weights=w.tolist(),
                history=history)


def score(model, obs):
    """Softmax over shared logits. Exchanging observations exchanges probabilities."""
    if (not isinstance(model, dict) or model.get('version') != VERSION or
            model.get('features') != list(FEATURES) or model.get('observations') != list(OBS)):
        raise ValueError('Incompatible G1-13D policy')
    w = np.asarray(model.get('weights'), dtype=np.float64)
    if w.shape != (len(FEATURES),) or not np.isfinite(w).all():
        raise ValueError('Invalid policy weights')
    z = _logits(_features(_observations(obs)), w)
    p = np.exp(z-z.max())
    return p/p.sum()


def choose(method, obs, model=None):
    """Return a row index. Resolve exact ties by distance, then physical left (+Y)."""
    x = _observations(obs)
    y = x[:, 0]
    if method == 'fixed':
        return int(y.argmax())
    if method == 'learned':
        p = score(model, x)
        if p[0] != p[1]:
            return int(p.argmax())
    elif method == 'geometry':
        # Baseline only. Upper palm target centres, as checked by verify_d13.
        inside = (y-.245 >= x[:, 5]-1e-9) & (y+.245 <= x[:, 6]+1e-9)
        if inside[0] != inside[1]:
            return int(inside.argmax())
    elif method != 'nearest':
        raise ValueError('Unknown choice method')
    # Forward distance d is identical within the pair.
    return min(range(2), key=lambda i: (abs(y[i]), -y[i]))
