"""Robustness of the C2 final policies to realistic perturbations on the v3 confirmation set (docs/PERTURBATION_EVAL.md). No training.

Same protocol and code as the one-shot confirmation run (scripts/run_confirm_eval.py -> run_curriculum_eval.run: deterministic ONNX actions,
ground starts, one-stage pool per tier, per structure the first 20 episodes by start order, env params of the C2 acceptance), on the
perturbation player Builds/ClimbPerturb (built from the committed ClimbTraining scene with ClimberAgentPerturbation.cs; hash-checked against
results/climb-perturb/player-sha256.txt). Pools are written with the exact text of the confirmation pools, so their sha256 equals the
pre-registered ones (checked). Models: the pre-registered C2 final checkpoints (sha256 checked), read from the layer3 worktree.

One variable per condition, everything else at its default:
  baseline   : no perturbation (default-behaviour check against the confirmation run, and the paired reference)
  arm75/arm50: perturb_left_arm_force 0.75 / 0.50 (left arm force cap, held and free)
  noise05/10 : perturb_obs_noise_std 0.05 / 0.10 (Gaussian, every observation element, clamped to [-1,1])
  delay1/2   : perturb_action_delay 1 / 2 decisions
Writes results/perturb-eval/<condition>__<model>/<set>/report.json (re-running skips finished pairs). The confirmation results in
results/confirm-eval are not touched. Analysis: scripts/analyze_perturb_eval.py."""
import argparse
import json
from pathlib import Path
import run_curriculum_eval as base

ROOT = base.ROOT
OUT = ROOT/'results/perturb-eval'
PLAYER = ROOT/'Builds/ClimbPerturb/Climb.exe'
PLAYER_MANIFEST = ROOT/'results/climb-perturb/player-sha256.txt'
MANIFEST = ROOT/'structures/box-stacks-v3-confirm/manifest.json'
SETS = ['confirm-easy', 'confirm-standard', 'confirm-hard']
EXP = Path(r'C:\dev\physai-exp')
MODELS = {'c2_s2026': EXP/'results/climb_curriculum_c2_s2026/Climb/Climb-8000057.onnx', 'c2_s2027': EXP/'results/climb_curriculum_c2_s2027/Climb/Climb-8000027.onnx'}
MODEL_SHA256 = {'c2_s2026': 'bb08ab192e15bb80e01344672b408ac7b5590cc194064d7a21a2e73cc21f0134', 'c2_s2027': '32e71adee65e4d90acdf718911394204d3c5b46ec87ccf9c05ba1987718955d2'}
POOL_SHA256_PREFIX = {'confirm-easy': '755bd2e7', 'confirm-standard': '5d00c2da', 'confirm-hard': '7beb59f3'}  # docs/LAYER3_CONFIRMATION_PREREG.md §4.1
CONDITIONS = {'baseline': {}, 'arm75': {'perturb_left_arm_force': .75}, 'arm50': {'perturb_left_arm_force': .5},
              'noise05': {'perturb_obs_noise_std': .05}, 'noise10': {'perturb_obs_noise_std': .10},
              'delay1': {'perturb_action_delay': 1.0}, 'delay2': {'perturb_action_delay': 2.0}}
DEFAULT_PARAMS = dict(base.ENV_PARAMS)


def pool_file(eval_set):
    """Byte-identical to the confirmation pools (same text as run_confirm_eval.pool_file), under results/perturb-eval/pools."""
    tier = eval_set.split('-')[1].capitalize()
    entries = [dict(id=e['id'], path=e['path'], sha256=e['sha256'], cluster=e['id']) for e in json.loads(MANIFEST.read_text())['structures'] if e['difficulty'] == tier]
    c1 = json.loads(base.CURRICULUM.read_text())
    folder = OUT/'pools';folder.mkdir(parents=True, exist_ok=True);path = folder/f'{eval_set}.json'
    document = dict(version=1, root='../../..', rule=f'confirmation pool {eval_set}; not used for training or model selection', twoStepShare=0.0, twoStep=c1['twoStep'],
                    stages=[dict(name='eval', pool='eval', structures=entries)], validation=[])
    text = json.dumps(document, indent=2)+'\n'
    if not path.exists():path.write_text(text, encoding='utf-8')
    assert path.read_text() == text and base.sha(path).startswith(POOL_SHA256_PREFIX[eval_set]), f'{path} differs from the pre-registered confirmation pool'
    return path, entries


base.OUT, base.PLAYER, base.pool_file = OUT, PLAYER, pool_file


def main():
    p = argparse.ArgumentParser();p.add_argument('--only', nargs='*');p.add_argument('--models', nargs='*', default=list(MODELS));a = p.parse_args()
    for k, m in MODELS.items():assert base.sha(m) == MODEL_SHA256[k], f'{m} is not the pre-registered checkpoint'
    for line in PLAYER_MANIFEST.read_text().splitlines():
        if line.strip():
            digest, name = line.split(' ', 1)
            assert base.sha(PLAYER.parent/name.lstrip('*')) == digest, f'player build file {name} does not match the recorded hash'
    for s in SETS:pool_file(s)
    for condition, extra in CONDITIONS.items():
        if a.only and condition not in a.only:continue
        base.ENV_PARAMS = dict(DEFAULT_PARAMS, **extra)  # run() reads the module global; one variable changed per condition
        for label in a.models:
            for eval_set in SETS:base.run(f'{condition}__{label}', MODELS[label], eval_set)
    base.ENV_PARAMS = dict(DEFAULT_PARAMS)


if __name__ == '__main__':
    import player_guard;player_guard.install()  # leftover check, kill-on-exit job, player log cap (player_guard.py)
    main()
