"""Candidate geometry for one- and two-level fixed warehouse crates.

All coordinates are relative to the actual start. IDs and trial outcomes are
not inputs. The two policies reuse 13D's shared action-value features.
"""
import numpy as np
from choice13 import _features, _logits, score

LANES = tuple(i/100 for i in range(-12,13,2) if i)
EPS = 1e-9


def candidates(cfg, start_y):
    low, high = cfg['lower'], cfg.get('shift', cfg['lower'])
    dual = 'upper' in cfg
    goal = -start_y if dual else low
    result = []
    for y in LANES:
        # Width 1 m. Half spans 245 mm for palms, 118.5 mm for stance
        # plus a conservative 80 mm lateral allowance for each foot.
        margin = .255 - abs(y-low)
        upper = .255 - abs(y-high)
        feet = min(.5 - .1985 - abs(y-c) for c in (low,high))
        result.append(dict(lane=y, lower_ok=margin>=-EPS, upper_ok=upper>=-EPS,
            margin=round(min(margin,upper),9), foot_margin=round(feet,9),
            goal_error=round(abs(y-goal),9), hand_y=[y+.245,y-.245],
            stance_y=[y+.1185,y-.1185]))
    return result


def select(options, method, feedback, model=None):
    """Select a lateral pair and prospective stance. Never roll out alternatives."""
    lower = [c for c in options if c['lower_ok']]
    common = [c for c in lower if c['upper_ok'] and c['foot_margin'] >= -EPS]
    if not lower:
        raise ValueError('No pair fits the first rim')
    pool = common or lower
    y = np.array([c['lane'] for c in pool])
    if method == 'plan':
        # Clearance in metres at the narrower rim. For equal clearance prefer
        # less final correction, less lateral travel, then the left side.
        key = lambda i: (pool[i]['margin'], -pool[i]['goal_error'], -abs(y[i]), y[i])
        scores = None
    elif method in ('seed17','seed83'):
        if model is None or model['seed'] != int(method[4:]):
            raise ValueError('Wrong model')
        obs = np.array([[v,*feedback] for v in y])
        # The D network scores one candidate at a time. Check its original
        # two-way interface before normalizing over a variable number of pairs.
        z = _logits(_features(obs), np.asarray(model['weights'], dtype=float))
        if len(pool) > 1:
            check = np.exp(z[:2] - np.max(z[:2]))
            np.testing.assert_allclose(check/check.sum(),score(model, obs[:2]),atol=1e-12)
        p = np.exp(z - z.max())
        scores = {str(lane):float(prob) for lane,prob in zip(y,p/p.sum())}
        key = lambda i: (z[i],-abs(y[i]),y[i])
    else:
        raise ValueError('Unknown planner')
    idx = max(range(len(pool)),key=key)
    return pool[idx], len(common), scores
