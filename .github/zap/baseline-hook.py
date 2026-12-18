# ZAP baseline hook: write the reports for the target site only.
# ZAP still records other sites the browser touches (login, analytics,
# gov.bc.ca pages), but they are left out of the reports. The Insights section
# (traffic statistics for every site seen) is left out because it can't be
# filtered by site.
import os

SECTIONS = "alertcount|instancecount|alertdetails"


def zap_pre_shutdown(zap):
    site = os.environ["SITE"]
    for template, filename, sections in (("traditional-html", "report_html.html", SECTIONS),
                                         ("traditional-json", "report_json.json", None),
                                         ("traditional-md", "report_md.md", SECTIONS)):
        zap.reports.generate(title=f"ZAP Baseline Scan - {site}", template=template,
                             sites=site, sections=sections, reportdir="/zap/wrk",
                             reportfilename=filename)
