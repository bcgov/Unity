#!/usr/bin/env bash
# Appends a ZAP results summary (badge + count table) to the GitHub job summary.
#
# Usage: zap-summary.sh <zap-traditional-report.json> <title> [extra markdown line]
#
# Only alert names, risk levels and instance counts are written, never evidence
# (it can contain data from authenticated responses).
set -euo pipefail

JSON=${1:?report json path required}
TITLE=${2:?title required}
EXTRA=${3:-}
OUT=${GITHUB_STEP_SUMMARY:-/dev/stdout}

if [ ! -s "$JSON" ]; then
  {
    echo "## 🛡️ $TITLE"
    echo "![ZAP](https://img.shields.io/badge/ZAP-No_report-lightgrey)"
    echo
    echo "⚠️ No ZAP report was produced; check the job log."
  } >> "$OUT"
  exit 0
fi

count() { jq --arg r "$1" '[.site[]?.alerts[]? | select(.riskcode == $r)] | length' "$JSON"; }
HIGH=$(count 3)
MEDIUM=$(count 2)
LOW=$(count 1)
INFO=$(count 0)
TOTAL=$((HIGH + MEDIUM + LOW + INFO))

if   [ "$HIGH" -gt 0 ];   then BADGE="ZAP-High_risk_alerts-red"
elif [ "$MEDIUM" -gt 0 ]; then BADGE="ZAP-Medium_risk_alerts-orange"
elif [ "$LOW" -gt 0 ];    then BADGE="ZAP-Low_risk_alerts-yellow"
else                           BADGE="ZAP-No_risk_alerts-brightgreen"
fi

{
  echo "## 🛡️ $TITLE"
  echo "![ZAP](https://img.shields.io/badge/$BADGE)"
  [ -n "$EXTRA" ] && { echo; echo "$EXTRA"; }
  echo "### 📊 Summary"
  echo "| Risk | Alerts |"
  echo "|------|--------|"
  echo "| 🔴 High | \`$HIGH\` |"
  echo "| 🟠 Medium | \`$MEDIUM\` |"
  echo "| 🟡 Low | \`$LOW\` |"
  echo "| 🔵 Informational | \`$INFO\` |"
  if [ "$TOTAL" -gt 0 ]; then
    echo
    echo "<details><summary>🔎 $TOTAL alert type(s)</summary>"
    echo
    echo "| Risk (confidence) | Alert | Instances |"
    echo "|------|-------|-----------|"
    jq -r '[.site[]?.alerts[]?] | sort_by(-(.riskcode | tonumber), .name) | .[]
           | "| \(.riskdesc) | [\(.name)](https://www.zaproxy.org/docs/alerts/\(.pluginid)/) [\(.pluginid)] | \(.count) |"' "$JSON"
    echo
    echo "</details>"
  fi
  echo
  echo "_Passive scan only._"
  echo
} >> "$OUT"
