#!/usr/bin/env bash
# Runs a passive ZAP baseline scan and writes report_html.html, report_json.json
# and report_md.md for the target site only into <output-dir>.
#
# Usage: zap-baseline.sh <target-url> <output-dir>
set -euo pipefail

TARGET=${1:?target url required}
OUT=${2:?output dir required}
SITE=$(sed -E 's#^(https?://[^/]+).*#\1#' <<< "$TARGET")

mkdir -p "$OUT" && chmod 777 "$OUT"
cp "$(dirname "$0")/baseline-hook.py" "$OUT/"

# -j: AJAX spider for single-page apps; -m 3: cap the traditional spider at 3 min;
# -I: warnings don't set a failing exit code. Findings never fail the job.
docker run --rm -e SITE="$SITE" -e PYTHONDONTWRITEBYTECODE=1 -v "$OUT:/zap/wrk:rw" ghcr.io/zaproxy/zaproxy:stable \
  zap-baseline.py -t "$TARGET" -j -m 3 -I --hook=/zap/wrk/baseline-hook.py || true

rm -rf "$OUT/baseline-hook.py" "$OUT/__pycache__" 2>/dev/null || true
# The JSON template has no Insights section switch; drop it here to match.
if [ -s "$OUT/report_json.json" ]; then
  jq "del(.insights)" "$OUT/report_json.json" > "$OUT/report.tmp" && mv "$OUT/report.tmp" "$OUT/report_json.json"
fi
