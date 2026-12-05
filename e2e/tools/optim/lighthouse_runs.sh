#!/bin/bash
# Optimisation (06): N Lighthouse runs per page, mobile + desktop, against a running server.
# usage (from src/e2e): PAGES="accueil=/ histoire=/seances/couple/une-soiree-au-canal-de-lachine" \
#         BASE=http://127.0.0.1:5016 tools/optim/lighthouse_runs.sh <outdir> [runs=3]
# then: python3 -I tools/optim/lh_summary.py <outdir>   (median table)
OUT=$1; RUNS=${2:-3}; BASE=${BASE:-http://127.0.0.1:5016}; mkdir -p "$OUT"
for pg in $PAGES; do name=${pg%%=*}; path=${pg#*=}
  for ff in mobile desktop; do
    for r in $(seq "$RUNS"); do
      preset=""; [ "$ff" = desktop ] && preset="--preset=desktop"
      npx lighthouse "$BASE$path" $preset --chrome-path="${CHROME_PATH:-/usr/bin/google-chrome}" \
        --chrome-flags="--headless=new --no-sandbox" --only-categories=performance,accessibility,best-practices,seo \
        --output=json --output-path="$OUT/$name-$ff-$r.json" --quiet 2>/dev/null
    done
  done
done
