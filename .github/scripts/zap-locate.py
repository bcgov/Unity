#!/usr/bin/env python3
"""Show where selected ZAP alerts were raised.

Usage: zap-locate.py <zap api url> <site url>

Reads a running ZAP and appends a table to the GitHub job summary, which is
public. Matched text, query values, response bodies and IDs are never written:
only masked paths, library names/versions and lengths.
"""
import json
import os
import re
import sys
import urllib.parse
import urllib.request

LIBRARY, REDIRECT = "10003", "10044"


def api(base, path, **params):
    url = f"{base}/JSON/{path}/?{urllib.parse.urlencode(params)}"
    with urllib.request.urlopen(url, timeout=60) as response:
        return json.load(response)


def mask(text):
    text = re.sub(r"[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}", "{id}", text)
    text = re.sub(r"[0-9a-fA-F]{16,}", "{hash}", text)
    text = re.sub(r"\d{4,}", "{n}", text)
    return re.sub(r"[^A-Za-z0-9/._{}~-]", "?", text)[:160]


def location(url):
    """Masked path plus query parameter names, never their values."""
    parts = urllib.parse.urlsplit(url)
    names = sorted({mask(n) for n, _ in urllib.parse.parse_qsl(parts.query, keep_blank_values=True)})
    return mask(parts.path) + (f" (query: {', '.join(names)})" if names else "")


def header(headers, name):
    found = re.search(rf"^{name}:\s*(.*?)\s*$", headers, re.I | re.M)
    return found.group(1) if found else ""


def details(alert, message):
    other = alert.get("other", "")
    headers = message.get("responseHeader", "")
    body = message.get("responseBody", "")
    if alert["pluginId"] == LIBRARY:
        found = re.search(r"library\s+([\w.@/-]{1,40}),?\s+version\s+([\w.-]{1,30})", other)
        return f"{found.group(1)} {found.group(2)}" if found else "library name not given"
    target = header(headers, "location")
    parts = urllib.parse.urlsplit(target)
    return (f"redirects to {mask(parts.netloc)}{mask(parts.path)}, "
            f"address {len(target)} characters, body {len(body)} characters")


def main():
    base, site = sys.argv[1:3]
    rows = set()
    for alert in api(base, "alert/view/alerts", baseurl=site)["alerts"]:
        if alert["pluginId"] not in (LIBRARY, REDIRECT):
            continue
        try:
            message = api(base, "core/view/message", id=alert["messageId"])["message"]
            detail = details(alert, message)
        except Exception as error:  # the error text could hold response data
            detail = f"could not read ({type(error).__name__})"
        rows.add((alert["risk"], alert["pluginId"], alert.get("method", ""), location(alert["url"]), detail))

    lines = ["### 🛡️ Alert locations"]
    if rows:
        lines += ["| Risk | Alert | Method | Path | Detail |", "|---|---|---|---|---|"]
        lines += ["| " + " | ".join(row) + " |" for row in sorted(rows)]
    else:
        lines += ["No vulnerable libraries or redirects found."]
    with open(os.environ.get("GITHUB_STEP_SUMMARY", os.devnull), "a", encoding="utf-8") as summary:
        summary.write("\n".join(lines) + "\n\n")
    sys.stdout.reconfigure(encoding="utf-8")
    print("\n".join(lines))


if __name__ == "__main__":
    main()
