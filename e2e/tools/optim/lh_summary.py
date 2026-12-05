# Optimisation (06): median Lighthouse table from lighthouse_runs.sh output. usage: python3 -I lh_summary.py <dir>
import json,sys,glob,statistics,re,collections
rows=collections.defaultdict(list)
for f in sorted(glob.glob(sys.argv[1]+'/*.json')):
    m=re.match(r'(.*)-(mobile|desktop)-(\d+)\.json',f.split('/')[-1]); d=json.load(open(f)); a=d['audits']; c=d['categories']
    rows[(m.group(1),m.group(2))].append(dict(perf=round(c['performance']['score']*100),a11y=round(c['accessibility']['score']*100),bp=round(c['best-practices']['score']*100),seo=round(c['seo']['score']*100),
      lcp=a['largest-contentful-paint']['numericValue'],fcp=a['first-contentful-paint']['numericValue'],tbt=a['total-blocking-time']['numericValue'],cls=a['cumulative-layout-shift']['numericValue'],kb=a['total-byte-weight']['numericValue']/1024,
      img=sum(i.get('transferSize',0) for i in a['network-requests']['details']['items'] if i.get('resourceType')=='Image')/1024))
print('| Page | Form | Perf | A11y | BP | SEO | LCP s | FCP s | TBT ms | CLS | Poids Ko | Images Ko |'); print('|'+'---|'*12)
for (p,ff),rs in rows.items():
    md=lambda k: statistics.median(r[k] for r in rs)
    print(f"| {p} | {ff} | {md('perf'):.0f} | {md('a11y'):.0f} | {md('bp'):.0f} | {md('seo'):.0f} | {md('lcp')/1000:.1f} | {md('fcp')/1000:.1f} | {md('tbt'):.0f} | {md('cls'):.3f} | {md('kb'):.0f} | {md('img'):.0f} |  (n={len(rs)}, perf {[r['perf'] for r in rs]})")
