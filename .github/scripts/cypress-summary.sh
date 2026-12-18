#!/usr/bin/env bash
# Appends a Cypress results summary to the GitHub job summary: a pass/fail
# badge and Cypress's own "(Run Finished)" table copied from its output.
#
# Usage: cypress-summary.sh <cypress-log>
# Env:   ENV_NAME, BUILD_LABEL, OUTCOME (Cypress step outcome),
#        ZAP_READY ("true" when run through ZAP)
set -euo pipefail

LOG=$(sed 's/\x1b\[[0-9;]*[A-Za-z]//g' "${1:?cypress log path required}" 2>/dev/null || true)
OUT=${GITHUB_STEP_SUMMARY:-/dev/stdout}

num() { [[ "${1:-}" =~ ^[0-9]+$ ]] && echo "$1" || echo 0; }

# Totals row: "✔ All specs passed! 00:24 114 74 - 40 -" or "✖ 2 of 8 failed (25%) ..."
ROW=$(grep -E 'All specs passed!|[0-9]+ of [0-9]+ failed \(' <<< "$LOG" | tail -1 || true)
read -r TESTS _PASSED FAILED _PENDING _SKIPPED <<< "$(awk 'NF >= 5 {print $(NF-4), $(NF-3), $(NF-2), $(NF-1), $NF}' <<< "$ROW")"
TESTS=$(num "${TESTS:-}"); FAILED=$(num "${FAILED:-}")

# Cypress's own "(Run Finished)" table, from its header line to the totals row.
RESULTS=$(sed -n '/(Run Finished)/,/All specs passed!\|[0-9]\+ of [0-9]\+ failed (/p' <<< "$LOG" | sed '1{/(Run Finished)/d}' | sed '/./,$!d' || true)
SPECS=$(grep -cE '│ +(✔|✖) ' <<< "$RESULTS" || true)

if [[ "$FAILED" -gt 0 || "$TESTS" -eq 0 || "${OUTCOME:-}" != "success" ]]; then
  BADGE="![Tests](https://img.shields.io/badge/Tests-Failing-red)"
else
  BADGE="![Tests](https://img.shields.io/badge/Tests-Passing-brightgreen)"
fi
VIA=""; [ "${ZAP_READY:-}" = "true" ] && VIA=" · ZAP Proxy"

{
  echo "## Cypress E2E Results — ${ENV_NAME:-}"
  echo "$BADGE"
  echo
  echo "Build: \`${BUILD_LABEL:-unversioned}\` · Specs: \`${SPECS:-0}\`${VIA}"
  if [ -n "$RESULTS" ]; then
    echo
    echo '```'
    echo "$RESULTS"
    echo '```'
  fi
  echo
} >> "$OUT"
