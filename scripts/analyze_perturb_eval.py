"""Analysis of scripts/run_perturb_eval.py (docs/PERTURBATION_EVAL.md).

Scored structures: those that pass the geometry check (docs/data/confirm/audit.csv, feasible=1), as in the confirmation analysis.
Per condition x seed x tier: structure-weighted success (20 episodes per structure), 95% cluster bootstrap (each structure its own cluster,
10000 resamples, seed 1, scripts/analyze_curriculum_eval.bootstrap), the paired difference to the baseline of the same seed (per-structure
success difference, same bootstrap over structures), and Fall/OutOfBounds/UnrecoverableGrip/Timeout shares.
Default-behaviour check: baseline per-structure successes vs the one-shot confirmation run (docs/data/confirm/structures.csv).
Writes docs/data/perturb/summary.json and structures.csv and prints a table."""
import collections
import csv
import json
import random
import statistics
from pathlib import Path
import analyze_curriculum_eval as prior
import run_perturb_eval as run

ROOT = Path(__file__).resolve().parents[1]
BOOT = 10000


def paired(diffs, seed=1):
    keys = sorted(diffs);rng = random.Random(seed);means = []
    for _ in range(BOOT):means.append(statistics.mean(diffs[keys[rng.randrange(len(keys))]] for _ in keys))
    means.sort();return [means[int(.025*BOOT)], means[int(.975*BOOT)-1]]


def main():
    audit = {r['id']: r for r in csv.DictReader(open(ROOT/'docs/data/confirm/audit.csv', encoding='utf-8'))}
    original = {(r['model'], r['set'], r['structure']): int(r['success']) for r in csv.DictReader(open(ROOT/'docs/data/confirm/structures.csv', encoding='utf-8'))}
    per = {}
    out, rows = dict(conditions=run.CONDITIONS, sets=run.SETS, results={}, defaultCheck={}), []
    for condition in run.CONDITIONS:
        for model in run.MODELS:
            for eval_set in run.SETS:
                f = run.OUT/f'{condition}__{model}'/eval_set/'report.json'
                if not f.exists():continue
                rep = json.loads(f.read_text());by = collections.defaultdict(list)
                for r in rep['episodes']:by[r['structure']].append(r)
                assert all(len(v) == 20 for v in by.values())
                ids = [i for i in sorted(by) if audit[i]['feasible'] == '1']
                wins = {i: sum(r['success'] == '1' for r in by[i]) for i in by};per[(condition, model, eval_set)] = wins
                s = {i: wins[i]/20 for i in ids};eps = [r for i in ids for r in by[i]]
                reasons = collections.Counter(r['reason'] for r in eps)
                res = dict(n=len(ids), excluded=len(by)-len(ids), mean=statistics.mean(s.values()), ci95=prior.bootstrap(s, {i: i for i in s}),
                           reasons={k: reasons[k]/len(eps) for k in ('Success', 'Fall', 'OutOfBounds', 'UnrecoverableGrip', 'Timeout')},
                           envParams=rep['summary']['envParams'], modelSha256=rep['summary']['modelSha256'], playerSha256=rep['summary']['playerSha256'], poolSha256=rep['summary']['poolSha256'])
                if condition != 'baseline' and ('baseline', model, eval_set) in per:
                    b = per[('baseline', model, eval_set)];d = {i: (wins[i]-b[i])/20 for i in ids}
                    res['diffVsBaseline'] = dict(mean=statistics.mean(d.values()), ci95=paired(d))
                if condition == 'baseline':
                    same = sum(wins[i] == original[(model, eval_set, i)] for i in by)
                    check = dict(structures=len(by), identicalSuccessCount=same,
                                 baselineEpisodesSuccess=sum(wins.values()), confirmationEpisodesSuccess=sum(original[(model, eval_set, i)] for i in by))
                    # Run-to-run control: the original confirmation player rerun (scripts/run_perturb_control.py).
                    cf = ROOT/'results/perturb-eval-control'/f'original-rerun__{model}'/eval_set/'report.json'
                    if cf.exists():
                        cby = collections.defaultdict(int)
                        for r in json.loads(cf.read_text())['episodes']:cby[r['structure']] += r['success'] == '1'
                        check['control'] = dict(rerunEpisodesSuccess=sum(cby[i] for i in by),
                                                rerunVsConfirmationIdentical=sum(cby[i] == original[(model, eval_set, i)] for i in by),
                                                baselineVsRerunIdentical=sum(cby[i] == wins[i] for i in by),
                                                rerunVsConfirmationAbsDiffEpisodes=sum(abs(cby[i]-original[(model, eval_set, i)]) for i in by),
                                                baselineVsConfirmationAbsDiffEpisodes=sum(abs(wins[i]-original[(model, eval_set, i)]) for i in by),
                                                baselineVsRerunAbsDiffEpisodes=sum(abs(wins[i]-cby[i]) for i in by))
                    out['defaultCheck'][f'{model}/{eval_set}'] = check
                out['results'].setdefault(condition, {}).setdefault(model, {})[eval_set] = res
                for i in by:rows.append(dict(condition=condition, model=model, set=eval_set, structure=i, feasible=audit[i]['feasible'], success=wins[i], episodes=20))
    dst = ROOT/'docs/data/perturb';dst.mkdir(parents=True, exist_ok=True)
    (dst/'summary.json').write_text(json.dumps(out, indent=2)+'\n', encoding='utf-8')
    with open(dst/'structures.csv', 'w', newline='', encoding='utf-8') as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
    print('default check:', json.dumps(out['defaultCheck']))
    for c, models in out['results'].items():
        for m, sets in models.items():
            print(f'{c:9s} {m:9s} '+'  '.join(f"{k[8:]}={v['mean']*100:5.1f}[{v['ci95'][0]*100:.1f},{v['ci95'][1]*100:.1f}]"+(f" d={v['diffVsBaseline']['mean']*100:+.1f}[{v['diffVsBaseline']['ci95'][0]*100:+.1f},{v['diffVsBaseline']['ci95'][1]*100:+.1f}]" if 'diffVsBaseline' in v else '')+f" F+O={(v['reasons']['Fall']+v['reasons']['OutOfBounds'])*100:.1f}" for k, v in sets.items()))


if __name__ == '__main__':main()
