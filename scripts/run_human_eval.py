"""Human-built structures: one command from structures/human-v1/*.json to the paper table and figure (docs/HUMAN_EVAL.md).

Steps (each can be skipped; nothing already finished is re-run unless the structures change):
  1. check    Unity batchmode HumanStructureTool.BatchRebuildManifest (scripts/human_structures.ps1, guarded; close the editor first):
              every file is re-parsed and validated (StructureJson), its start compared with the training two-step, re-settled
              (BoxStackSettlement) and geometry-checked (BoxStackFeasibility) -> <folder>/manifest.json. Problems are printed.
  2. evaluate Structures that parse, start like the two-step and settle are written to one curriculum pool (version 1, twoStepShare 0,
              sha256 per file) and run with both C2 final checkpoints on the original confirmation player
              (C:\\dev\\physai-exp\\Builds\\ClimbCurriculumC2, hash-checked): the confirmation protocol of scripts/run_curriculum_eval.py
              (deterministic ONNX actions, ground starts, 16 arenas, per structure the first 20 episodes by start order, C2 env params).
              Geometrically infeasible structures are run too but not scored (as in the confirmation analysis).
              Output: results/human-eval/<pool sha256[:12]>/ (a changed structure set gets a new folder, never mixed with an old run).
  3. analyze  scripts/analyze_human_eval.py (per structure, per author, CIs, failure stages, comparison with the v3 confirmation set,
              LaTeX table and figure).

Usage:  python scripts/run_human_eval.py                      (structures/human-v1, everything)
        python scripts/run_human_eval.py --folder structures/human-evaltest --paper-dir ""   (pipeline test)"""
import argparse
import hashlib
import json
import os
import subprocess
import sys
from pathlib import Path
import run_curriculum_eval as base

ROOT = base.ROOT
EXP = Path(r'C:\dev\physai-exp')
PLAYER = EXP/'Builds/ClimbCurriculumC2/Climb.exe'  # the player of the one-shot confirmation run
PLAYER_MANIFEST = EXP/'results/climb-curriculum-c2/player-sha256.txt'
MODELS = {'c2_s2026': EXP/'results/climb_curriculum_c2_s2026/Climb/Climb-8000057.onnx', 'c2_s2027': EXP/'results/climb_curriculum_c2_s2027/Climb/Climb-8000027.onnx'}
MODEL_SHA256 = {'c2_s2026': 'bb08ab192e15bb80e01344672b408ac7b5590cc194064d7a21a2e73cc21f0134', 'c2_s2027': '32e71adee65e4d90acdf718911394204d3c5b46ec87ccf9c05ba1987718955d2'}
TWO_STEP = 'structures/curriculum-v1/two-step.json'
EVAL_SET = 'human'


def text_sha(path):
    """Same hash as ClimbCurriculum.Load: sha256 of the UTF-8 text (BOM dropped, as File.ReadAllText does)."""
    return hashlib.sha256(Path(path).read_bytes().decode('utf-8-sig').encode('utf-8')).hexdigest()  # no newline translation


def check(folder):
    env = dict(os.environ, HUMAN_STRUCTURES_FOLDER=folder)
    cmd = ['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', str(ROOT/'scripts/human_structures.ps1'), '-Method', 'BatchRebuildManifest']
    print('CHECK', folder, '(Unity batchmode; the Unity editor must be closed)', flush=True)
    subprocess.run(cmd, cwd=ROOT, env=env, check=True)


def eligible(folder):
    manifest = json.loads((ROOT/folder/'manifest.json').read_text(encoding='utf-8'))
    ok, rejected = [], []
    for e in manifest['structures']:
        why = [w for w, bad in (('start differs from the training two-step', not e['startMatchesTwoStep']), (f"settlement failed ({e['resettleReason']})", not e['resettlePassed'])) if bad]
        if why:rejected.append(dict(id=e['id'], reasons=why))
        else:ok.append(e)
    for p in manifest['problems']:
        if not any(p.startswith(r['id']+':') for r in rejected):rejected.append(dict(id=p.split(':')[0], reasons=[p.split(':', 1)[1].strip()]))
    return manifest, ok, rejected


def write_pool(entries):
    for e in entries:  # the manifest hash must still describe the file that is run
        assert text_sha(ROOT/e['path']) == e['sha256'], f"{e['path']} changed after the check; run the check again"
    two = dict(id='smoke-stairs', path=TWO_STEP, sha256=text_sha(ROOT/TWO_STEP), cluster='two-step')
    structures = [dict(id=e['id'], path=e['path'], sha256=e['sha256'], cluster=e['id']) for e in sorted(entries, key=lambda e: e['id'])]
    document = dict(version=1, root='../../../..', rule='human-built structures (Tools/Human Structures); evaluation only', twoStepShare=0.0, twoStep=two,
                    stages=[dict(name=EVAL_SET, pool=EVAL_SET, structures=structures)], validation=[])
    text = json.dumps(document, indent=2)+'\n';tag = hashlib.sha256(text.encode()).hexdigest()[:12]
    out = ROOT/'results/human-eval'/tag;(out/'pools').mkdir(parents=True, exist_ok=True)
    path = out/'pools'/f'{EVAL_SET}.json'
    if not path.exists():path.write_text(text, encoding='utf-8')
    assert path.read_text(encoding='utf-8') == text
    return out, path, structures


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--folder', default='structures/human-v1');p.add_argument('--skip-check', action='store_true');p.add_argument('--skip-eval', action='store_true')
    p.add_argument('--paper-dir', default=r'C:\dev\physai-paper\docs\paper', help='also write the LaTeX table and figure there ("" = only docs/paper/generated here)')
    a = p.parse_args();folder = a.folder.replace('\\', '/').rstrip('/')
    if not (ROOT/folder).is_dir() or not any(f.name != 'manifest.json' for f in (ROOT/folder).glob('*.json')):raise SystemExit(f'no structure JSON in {folder}')
    if not a.skip_check:check(folder)
    manifest, ok, rejected = eligible(folder)
    print(f"CHECKED {len(manifest['structures'])} parsed, {len(ok)} eligible, {len(rejected)} rejected, feasible {sum(e['feasible'] for e in ok)} of eligible")
    for r in rejected:print('  REJECTED', r['id'], '; '.join(r['reasons']))
    if not ok:raise SystemExit('no eligible structure')
    out, pool, structures = write_pool(ok)
    (out/'check.json').write_text(json.dumps(dict(folder=folder, manifestUnity=manifest.get('unityVersion'), eligible=[e['id'] for e in ok], rejected=rejected,
                                                  linkedPairs=manifest['linkedPairs']), indent=2)+'\n', encoding='utf-8')
    if not a.skip_eval:
        for k, m in MODELS.items():assert base.sha(m) == MODEL_SHA256[k], f'{m} is not the C2 final checkpoint'
        for line in PLAYER_MANIFEST.read_text().splitlines():
            if line.strip():
                digest, name = line.split(' ', 1)
                assert base.sha(PLAYER.parent/name.lstrip('*')) == digest, f'confirmation player file {name} does not match its recorded hash'
        base.OUT, base.PLAYER = out, PLAYER
        base.pool_file = lambda eval_set: (pool, structures)
        for label, model in MODELS.items():base.run(label, model, EVAL_SET)
    import analyze_human_eval
    analyze_human_eval.analyze(folder, out, a.paper_dir or None)


if __name__ == '__main__':
    import player_guard;player_guard.install()  # leftover check, kill-on-exit job, player log cap (player_guard.py)
    sys.exit(main())
