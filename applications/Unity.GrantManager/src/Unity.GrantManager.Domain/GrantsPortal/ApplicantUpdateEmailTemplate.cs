namespace Unity.GrantManager.GrantsPortal;

public static class ApplicantUpdateEmailTemplate
{
    // The Applicant Portal change email is generated from these hard-coded values; it is not stored as a template.
    public const string Subject = "{{applicant_id}} - {{applicant_name}} - {{change_action}}";

    public const string Body = """
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="width:100%;background-color:#f2f5f8;font-family:Arial,Helvetica,sans-serif;color:#25364a;">
          <tbody><tr><td align="center" style="padding:28px 12px;">
            <table role="presentation" width="680" cellpadding="0" cellspacing="0" style="width:100%;max-width:680px;background-color:#ffffff;border:1px solid #dce4eb;border-radius:12px;">
              <tbody>
                <tr><td style="padding:28px 32px 12px;">
                  <p style="margin:0 0 8px;color:#526b84;font-size:12px;font-weight:bold;letter-spacing:1px;">APPLICANT PORTAL</p>
                  <h1 style="margin:0 0 12px;font-size:26px;line-height:34px;color:#234075;">Applicant profile changes</h1>
                  <p style="margin:0;font-size:15px;line-height:24px;">An applicant has saved changes in the Applicant Portal. Review the details below.</p>
                </td></tr>
                <tr><td style="padding:12px 32px 28px;">{{notification_details}}</td></tr>
                <tr><td style="padding:20px 32px;background-color:#f8fafc;border-top:1px solid #dce4eb;font-size:12px;line-height:20px;color:#526b84;">
                  This is an automated notification from Unity Grant Management. The changes have been saved successfully.
                </td></tr>
              </tbody>
            </table>
          </td></tr></tbody>
        </table>
        """;
}
