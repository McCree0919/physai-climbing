"""Analysis of scripts/run_human_eval.py (docs/HUMAN_EVAL.md). Called by the runner; can also be run alone:
    python scripts/analyze_human_eval.py --out results/human-eval/<tag> [--folder structures/human-v1] [--paper-dir <dir>]

Scored structures: eligible (parse, two-step start, settle) and geometrically feasible (BoxStackFeasibility, as the confirmation
analysis). Unit = structure: mean success of its 20 deterministic ground-start episodes, structures equally weighted; 95% interval by
cluster bootstrap (each structure its own cluster, 10000 resamples, seed 1, analyze_curriculum_eval.bootstrap). Per author the same
bootstrap within the author's structures. Failure stage of a failed episode: below-level1 / level1-not-level2 / level2-not-goal
(analyze_curriculum_eval.stage).

Comparison with the v3 confirmation set (docs/data/confirm/structures.csv, same models, player and protocol):
  - tier reference: confirmation Easy / Standard / Hard means and CIs (docs/data/confirm/summary.json);
  - feature-matched: generator difficulty is a sampling parameter, not a property a hand-built structure has, so each human structure is
    compared with the feasible confirmation structures of the same number of levels and a total height within 0.10 m (if none, the same
    number of levels only; flagged). Difference = human success - matched confirmation mean, averaged over human structures, with the
    bootstrap over human structures.
Unmatched overall rate: successes / episodes over all scored structures (no matching; equals the structure mean because every structure
has 20 episodes), plus the same over all eligible structures including the geometrically infeasible ones (reported, not the headline).
Rounding: every rate is kept as an exact fraction (successes / episodes); percentages are rounded to one decimal half up, ties away from
zero (Fraction arithmetic, no binary floating point), the rule of docs/paper/README.md.
Writes docs/data/human/{summary.json,structures.csv}, docs/paper/generated/{human_results.tex,human_eval.pdf,human_eval.png} and, if
--paper-dir exists, the same table and figure to <paper-dir>/tables/human_results.tex and <paper-dir>/figures/human_eval.{pdf,png}."""
import argparse
import collections
import csv
import json
import random
import shutil
import statistics
from fractions import Fraction
from pathlib import Path
import analyze_curriculum_eval as prior

ROOT = Path(__file__).resolve().parents[1]
MODELS = ('c2_s2026', 'c2_s2027')
CONFIRM_TIERS = ('confirm-easy', 'confirm-standard', 'confirm-hard')
HEIGHT_TOL = .10
# Paper figure style (same values as docs/paper/figures/paper_style.py on the final-paper branch).
COLORS = {'c2_s2026': '#1f5fa8', 'c2_s2027': '#d9772b', 'confirm': '#7f7f7f'}


def paired_ci(values, seed=1):
    rng = random.Random(seed);n = len(values);means = sorted(statistics.mean(values[rng.randrange(n)] for _ in range(n)) for _ in range(prior.BOOT))
    return [means[int(.025*prior.BOOT)], means[int(.975*prior.BOOT)-1]]


def ci(scores):
    return prior.bootstrap(scores, {i: i for i in scores}) if len(scores) > 1 else [None, None]


def tex_escape(s):
    return ''.join('\\'+c if c in '&%$#_{}' else c for c in str(s))


def exact(x, n):
    """A stored float rate with denominator n (episodes) as the exact fraction it encodes; refuses values that are not k/n."""
    k = round(x*n);assert abs(x*n-k) < 1e-6, (x, n);return Fraction(k, n)


def pct(x, signed=False):
    """Exact fraction -> percent with one decimal, ties half up (away from zero); never rounds a binary float."""
    if x is None:return '--'
    assert isinstance(x, (Fraction, int)), f'pct needs an exact fraction, got {x!r}'
    q = int(abs(Fraction(x))*1000+Fraction(1, 2));sign = '-' if x < 0 and q else ('+' if signed else '')
    return f'{sign}{q//10}.{q % 10}'


def overall(by, ids, m):
    k = sum(by[i][f'{m}_success'] for i in ids);n = 20*len(ids)
    return dict(structures=len(ids), successes=k, episodes=n, rate=Fraction(k, n) if n else None)


def confirmation():
    feats = {e['id']: e['features'] for e in json.loads((ROOT/'structures/box-stacks-v3-confirm/manifest.json').read_text())['structures']}
    rows = [r for r in csv.DictReader(open(ROOT/'docs/data/confirm/structures.csv', encoding='utf-8')) if r['set'] in CONFIRM_TIERS and r['feasible'] == '1']
    success = {(r['model'], r['structure']): Fraction(int(r['success']), int(r['episodes'])) for r in rows}
    tiers = json.loads((ROOT/'docs/data/confirm/summary.json').read_text())['sets']
    return feats, sorted({r['structure'] for r in rows}), success, tiers


def analyze(folder, out, paper_dir=None):
    out = Path(out);check = json.loads((out/'check.json').read_text(encoding='utf-8'))
    manifest = {e['id']: e for e in json.loads((ROOT/folder/'manifest.json').read_text(encoding='utf-8'))['structures']}
    cfeats, cids, csucc, tiers = confirmation()
    per = {}  # (model, id) -> episodes
    for m in MODELS:
        rep = json.loads((out/m/'human/report.json').read_text(encoding='utf-8'))
        for r in rep['episodes']:per.setdefault((m, r['structure']), []).append(r)
    ids = check['eligible'];assert all(len(per[(m, i)]) == 20 for m in MODELS for i in ids), 'every eligible structure needs 20 episodes per model'
    scored = [i for i in ids if manifest[i]['feasible']];infeasible = [i for i in ids if not manifest[i]['feasible']]
    rows, matched, mmean = [], {}, {}
    for i in ids:
        f = manifest[i]['features'];same = [c for c in cids if cfeats[c]['levels'] == f['levels']]
        near = [c for c in same if abs(cfeats[c]['totalHeight']-f['totalHeight']) <= HEIGHT_TOL+1e-6];matched[i] = (near or same, not near)
        row = dict(structure=i, author=manifest[i]['author'], feasible=int(manifest[i]['feasible']), feasibilityReason=manifest[i]['feasibility'].get('reason', ''),
                   levels=f['levels'], totalHeight=round(f['totalHeight'], 3), maxRise=round(f['maxRise'], 3), overhangs=f['overhangCount'],
                   nearestTrainUnits=manifest[i]['nearestTrainUnits'], linkedToTraining=int(manifest[i]['linkedToTraining']),
                   matchedConfirm=len(matched[i][0]), matchedByLevelsOnly=int(matched[i][1]))
        for m in MODELS:
            eps = per[(m, i)];st = collections.Counter(prior.stage(r) for r in eps)
            row[f'{m}_success'] = sum(r['success'] == '1' for r in eps);row[f'{m}_belowLevel1'] = st['below-level1']
            row[f'{m}_level1NotLevel2'] = st['level1-not-level2'];row[f'{m}_level2NotGoal'] = st['level2-not-goal']
            if matched[i][0]:mmean[(m, i)] = statistics.mean(csucc[(m, c)] for c in matched[i][0])
            row[f'{m}_matchedConfirmMean'] = round(float(mmean[(m, i)]), 4) if matched[i][0] else ''
        rows.append(row)
    by = {r['structure']: r for r in rows}
    summary = dict(folder=folder, run=out.relative_to(ROOT).as_posix(), rejected=check['rejected'], eligible=len(ids), scored=len(scored), infeasibleNotScored=infeasible,
                   linkedPairs=check['linkedPairs'], linkedToTraining=[i for i in ids if manifest[i]['linkedToTraining']], heightTolerance=HEIGHT_TOL, models={})
    authors = sorted({by[i]['author'] for i in scored})
    for m in MODELS:
        s = {i: Fraction(by[i][f'{m}_success'], 20) for i in scored};eps = [r for i in scored for r in per[(m, i)]]
        res = dict(n=len(s), mean=statistics.mean(s.values()) if s else None, ci95=ci(s), structuresAll20=sum(v == 1 for v in s.values()), structuresZero=sum(v == 0 for v in s.values()),
                   failureStages=dict(collections.Counter(prior.stage(r) for r in eps if r['success'] != '1')), failureReasons=dict(collections.Counter(r['reason'] for r in eps if r['success'] != '1')),
                   fallOrOutOfBounds=Fraction(sum(r['reason'] in ('Fall', 'OutOfBounds') for r in eps), len(eps)) if eps else None, authors={},
                   overallUnmatched=overall(by, scored, m), overallAllEligible=overall(by, ids, m))
        for a in authors:
            sa = {i: v for i, v in s.items() if by[i]['author'] == a};res['authors'][a] = dict(n=len(sa), mean=statistics.mean(sa.values()), ci95=ci(sa))
        hm = [i for i in scored if (m, i) in mmean];d = [s[i]-mmean[(m, i)] for i in hm]
        res['vsMatchedConfirm'] = dict(n=len(d), humanMean=statistics.mean(s[i] for i in hm) if d else None,
                                       matchedConfirmMean=statistics.mean(mmean[(m, i)] for i in hm) if d else None,
                                       meanDifference=statistics.mean(d) if d else None, ci95=paired_ci(d) if len(d) > 1 else [None, None])
        res['confirmTiers'] = {t: dict(mean=exact(tiers[t][m]['mean'], tiers[t][m]['episodes']), ci95=[exact(c, tiers[t][m]['episodes']) for c in tiers[t][m]['ci95']],
                                       n=tiers[t][m]['feasible']) for t in CONFIRM_TIERS}
        summary['models'][m] = res
    dst = ROOT/'docs/data/human';dst.mkdir(parents=True, exist_ok=True)
    (dst/'summary.json').write_text(json.dumps(summary, indent=2, default=float)+'\n', encoding='utf-8')  # Fractions stored as floats; the table uses the exact values
    with open(dst/'structures.csv', 'w', newline='', encoding='utf-8') as fh:
        w = csv.DictWriter(fh, fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
    gen = ROOT/'docs/paper/generated';gen.mkdir(parents=True, exist_ok=True)
    (gen/'human_results.tex').write_text(table(summary, authors), encoding='utf-8')
    figure(summary, rows, scored, gen/'human_eval')
    if paper_dir and Path(paper_dir).is_dir():
        for sub, names in (('tables', ['human_results.tex']), ('figures', ['human_eval.pdf', 'human_eval.png'])):
            (Path(paper_dir)/sub).mkdir(exist_ok=True)
            for n in names:shutil.copyfile(gen/n, Path(paper_dir)/sub/n)
        print('PAPER', paper_dir, 'tables/human_results.tex, figures/human_eval.pdf')
    print(json.dumps({m: dict(n=v['n'], mean=v['mean'], ci95=v['ci95'], overallUnmatched=v['overallUnmatched'], vsMatched=v['vsMatchedConfirm']) for m, v in summary['models'].items()},
                     indent=1, default=float))
    print('WROTE docs/data/human/summary.json, structures.csv; docs/paper/generated/human_results.tex, human_eval.pdf')
    return summary


def table(summary, authors):
    a, b = (summary['models'][m] for m in MODELS)
    def cell(r):return f"{pct(r['mean'])} [{pct(r['ci95'][0])}, {pct(r['ci95'][1])}]" if r['ci95'][0] is not None else pct(r['mean'])
    lines = ['% Generated by scripts/analyze_human_eval.py from docs/data/human/summary.json (run '+tex_escape(summary['run'])+'). Do not edit by hand.',
             '\\begin{tabular}{lrcc}', '\\toprule', 'Structures & $n$ & C2 s2026 (\\%) & C2 s2027 (\\%) \\\\', '\\midrule']
    for au in authors:lines.append(f"Human, {tex_escape(au)} & {a['authors'][au]['n']} & {cell(a['authors'][au])} & {cell(b['authors'][au])} \\\\")
    lines.append(f"Human, all (no matching) & {a['n']} & {cell(a)} & {cell(b)} \\\\")
    oa, ob = a['overallAllEligible'], b['overallAllEligible']
    if oa['structures'] != a['n']:lines.append(f"Human, all incl.\\ infeasible & {oa['structures']} & {pct(oa['rate'])} & {pct(ob['rate'])} \\\\")
    va, vb = a['vsMatchedConfirm'], b['vsMatchedConfirm']
    if va['n']:
        lines.append(f"Confirmation, feature-matched & {va['n']} & {pct(va['matchedConfirmMean'])} & {pct(vb['matchedConfirmMean'])} \\\\")
        def diff(v):
            s = pct(v['meanDifference'], True)+(f" [{pct(v['ci95'][0], True)}, {pct(v['ci95'][1], True)}]" if v['ci95'][0] is not None else '')
            return s.replace('-', '$-$').replace('+', '$+$')
        lines.append(f"Difference (human $-$ matched) & & {diff(va)} & {diff(vb)} \\\\")
    lines.append('\\midrule')
    for t in CONFIRM_TIERS:lines.append(f"Confirmation {t.split('-')[1].capitalize()} & {a['confirmTiers'][t]['n']} & {cell(a['confirmTiers'][t])} & {cell(b['confirmTiers'][t])} \\\\")
    lines += ['\\bottomrule', '\\end{tabular}', f"% Eligible {summary['eligible']}, scored (feasible) {summary['scored']}, infeasible not scored {len(summary['infeasibleNotScored'])}, rejected {len(summary['rejected'])}.",
              '% Unmatched overall (successes/episodes, scored): '+', '.join(f"{m} {summary['models'][m]['overallUnmatched']['successes']}/{summary['models'][m]['overallUnmatched']['episodes']}" for m in MODELS)+'.']
    return '\n'.join(lines)+'\n'


def figure(summary, rows, scored, stem):
    import matplotlib;matplotlib.use('Agg');import matplotlib.pyplot as plt
    plt.rcParams.update({'font.size': 8, 'axes.spines.top': False, 'axes.spines.right': False, 'savefig.dpi': 300, 'font.family': 'DejaVu Sans'})
    fig, (ax, bx) = plt.subplots(1, 2, figsize=(7.0, 2.6), gridspec_kw=dict(width_ratios=[1.25, 1]))
    groups = [('Human\n(all)', None)]+[(f"Confirm\n{t.split('-')[1].capitalize()}", t) for t in CONFIRM_TIERS]
    for k, m in enumerate(MODELS):
        r = summary['models'][m];xs = [g+(k-.5)*.36 for g in range(len(groups))]
        vals = [float(r['mean'])]+[float(r['confirmTiers'][t]['mean']) for _, t in groups[1:]]
        cis = [[None if c is None else float(c) for c in ci_] for ci_ in [r['ci95']]+[r['confirmTiers'][t]['ci95'] for _, t in groups[1:]]]
        err = [[100*(v-c[0]) if c[0] is not None else 0 for v, c in zip(vals, cis)], [100*(c[1]-v) if c[1] is not None else 0 for v, c in zip(vals, cis)]]
        ax.bar(xs, [100*v for v in vals], .34, yerr=err, capsize=2, color=COLORS[m], label=m.replace('c2_', 'C2 '), error_kw=dict(lw=.8))
    ax.set_xticks(range(len(groups)));ax.set_xticklabels([g for g, _ in groups]);ax.set_ylabel('Success rate (%)');ax.set_ylim(0, 118);ax.set_yticks(range(0, 101, 20));ax.legend(frameon=False, loc='upper center', ncol=2)
    ax.set_title(f"(a) Structure-level success, 95% CI (human n={summary['scored']})", fontsize=8)
    for m in MODELS:
        pts = [(by_m, r[f'{m}_success']/20) for r in rows if r['structure'] in scored and (by_m := r[f'{m}_matchedConfirmMean']) != '']
        if pts:bx.scatter([100*p[0] for p in pts], [100*p[1] for p in pts], s=14, color=COLORS[m], alpha=.8, label=m.replace('c2_', 'C2 '))
    bx.plot([0, 100], [0, 100], color=COLORS['confirm'], lw=.8, ls='--');bx.set_xlim(-3, 103);bx.set_ylim(-3, 103)
    bx.set_xlabel('Feature-matched confirmation success (%)');bx.set_ylabel('Human structure success (%)');bx.set_title('(b) Per human structure', fontsize=8)
    fig.tight_layout();fig.savefig(str(stem)+'.pdf');fig.savefig(str(stem)+'.png');plt.close(fig)


if __name__ == '__main__':
    p = argparse.ArgumentParser();p.add_argument('--out', required=True);p.add_argument('--folder', default='structures/human-v1');p.add_argument('--paper-dir', default=r'C:\dev\physai-paper\docs\paper')
    a = p.parse_args();analyze(a.folder.replace('\\', '/').rstrip('/'), ROOT/a.out if not Path(a.out).is_absolute() else a.out, a.paper_dir or None)
