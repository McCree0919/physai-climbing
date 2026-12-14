"""Run-to-run control for the perturbation evaluation (docs/PERTURBATION_EVAL.md, default-behaviour check).

The curriculum evaluation is not reproducible episode by episode, only in aggregate (docs/LAYER3_CURRICULUM_C0C1.md). So a baseline on the
perturbation player that differs per structure from the one-shot confirmation run proves nothing by itself. This control reruns the
*original* confirmation player (C:\\dev\\physai-exp\\Builds\\ClimbCurriculumC2, hash-checked against its recorded manifest) with the same
models, pools (byte-identical, sha256 checked) and default env params. Then:
  original rerun vs confirmation   = the pipeline's own run-to-run variation;
  perturbation baseline vs original rerun / confirmation = what the perturbation build adds, if anything.
Writes results/perturb-eval-control/original-rerun__<model>/<set>/report.json. No confirmation or perturbation data is touched."""
from pathlib import Path
import run_curriculum_eval as base
import run_perturb_eval as perturb

EXP = Path(r'C:\dev\physai-exp')
PLAYER = EXP/'Builds/ClimbCurriculumC2/Climb.exe'
PLAYER_MANIFEST = EXP/'results/climb-curriculum-c2/player-sha256.txt'
OUT = perturb.ROOT/'results/perturb-eval-control'


def main():
    import argparse
    global PLAYER, PLAYER_MANIFEST
    ap = argparse.ArgumentParser();ap.add_argument('--player');ap.add_argument('--manifest');ap.add_argument('--label', default='original-rerun');a = ap.parse_args()
    # Diagnostic variant (section 4): e.g. --player Builds/ClimbPerturbScene-fd02d3f/Climb.exe --manifest results/climb-perturb-scene-fd02d3f/player-sha256.txt --label perturb-code-old-scene
    if a.player:PLAYER, PLAYER_MANIFEST = perturb.ROOT/a.player, perturb.ROOT/a.manifest
    for k, m in perturb.MODELS.items():assert base.sha(m) == perturb.MODEL_SHA256[k], f'{m} is not the pre-registered checkpoint'
    for line in PLAYER_MANIFEST.read_text().splitlines():
        if line.strip():
            digest, name = line.split(' ', 1)
            assert base.sha(PLAYER.parent/name.lstrip('*')) == digest, f'original player file {name} does not match the recorded hash'
    import shutil
    (OUT/'pools').mkdir(parents=True, exist_ok=True)
    for s in perturb.SETS:
        path, _ = perturb.pool_file(s)  # byte-identical confirmation pools, sha256 prefix checked
        shutil.copyfile(path, OUT/'pools'/path.name)  # run() hashes the pool next to its output folder; root ../../.. still resolves
    base.OUT, base.PLAYER, base.ENV_PARAMS = OUT, PLAYER, dict(perturb.DEFAULT_PARAMS)
    for label, model in perturb.MODELS.items():
        for eval_set in perturb.SETS:base.run(f'{a.label}__{label}', model, eval_set)


if __name__ == '__main__':
    import player_guard;player_guard.install()
    main()
