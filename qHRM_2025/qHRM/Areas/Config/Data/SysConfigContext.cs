using Microsoft.EntityFrameworkCore;
using qHRM.Models;
using qHRM.Areas.Email.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Threading.Tasks;
using System.Threading;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;

namespace qHRM.Area.Config
{
    public class SysConfigContext 
    {
        
        #region ==============Member Variables==============
        private readonly qHRMasterContext _hrmContext;
        private static volatile bool _preferPowerShellFallback = false;
        private static string _lastSmtpKey = null;
        #endregion

        public static bool PreferPowerShellFallback => _preferPowerShellFallback;

        public class BatchEmailItem
        {
            public int Id { get; set; }
            public string To { get; set; }
            public string Subject { get; set; }
            public string Body { get; set; }
            public string Attachment { get; set; }
        }

        #region ==============Constructors==============
        public SysConfigContext(qHRMasterContext hrmContext)
        {
            _hrmContext = hrmContext;
        }


        public IEnumerable<SysConfig> GetSysCongif()
        {
            try
            {
                var x = _hrmContext.SysConfig;
                return x;

            }
            catch (Exception ex) { throw ex; }
        }

        public int Update(SysConfig sysCfg)
        {
            try
            {
                var varChanges = _hrmContext.SysConfig.Attach(sysCfg);
                varChanges.State = EntityState.Modified;
                _hrmContext.SaveChanges();
                return 1;
            }
            catch (Exception ex) { throw ex; }
        }

        public bool GetAllowQcsEmailPasswordReset()
        {
            try
            {
                var conn = _hrmContext.Database.GetDbConnection();
                bool shouldClose = conn.State != System.Data.ConnectionState.Open;
                if (shouldClose) conn.Open();
                try
                {
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = @"
                        IF OBJECT_ID(N'[dbo].[SYS_AuthConfig]', N'U') IS NOT NULL
                            SELECT [Setting_Val] FROM [dbo].[SYS_AuthConfig] WHERE [Setting_Key] = 'AllowQcsEmailPasswordReset'
                        ELSE
                            SELECT 'true'";
                    var val = cmd.ExecuteScalar()?.ToString();
                    if (string.IsNullOrWhiteSpace(val)) return true;
                    return string.Equals(val.Trim(), "true", StringComparison.OrdinalIgnoreCase) || val.Trim() == "1";
                }
                finally
                {
                    if (shouldClose) conn.Close();
                }
            }
            catch
            {
                return true;
            }
        }

        public void SetAllowQcsEmailPasswordReset(bool allow, int? modifiedBy = null)
        {
            var conn = _hrmContext.Database.GetDbConnection();
            bool shouldClose = conn.State != System.Data.ConnectionState.Open;
            if (shouldClose) conn.Open();
            try
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dbo].[SYS_AuthConfig]') AND type = 'U')
                    BEGIN
                        CREATE TABLE [dbo].[SYS_AuthConfig] (
                            [Setting_Key]  NVARCHAR(100) NOT NULL PRIMARY KEY,
                            [Setting_Val]  NVARCHAR(200) NOT NULL,
                            [Description]  NVARCHAR(300) NULL,
                            [Mdf_By]       INT NULL,
                            [Mdf_DateTime] DATETIME NOT NULL DEFAULT GETDATE()
                        );
                    END
                    IF EXISTS (SELECT 1 FROM [dbo].[SYS_AuthConfig] WHERE [Setting_Key] = 'AllowQcsEmailPasswordReset')
                        UPDATE [dbo].[SYS_AuthConfig]
                        SET [Setting_Val] = @Val, [Mdf_By] = @MdfBy, [Mdf_DateTime] = GETDATE()
                        WHERE [Setting_Key] = 'AllowQcsEmailPasswordReset'
                    ELSE
                        INSERT INTO [dbo].[SYS_AuthConfig] ([Setting_Key], [Setting_Val], [Description], [Mdf_By], [Mdf_DateTime])
                        VALUES ('AllowQcsEmailPasswordReset', @Val, 'Allow @qcs-qatar.com email accounts to use Forgot Password', @MdfBy, GETDATE());";

                var pVal = cmd.CreateParameter();
                pVal.ParameterName = "@Val";
                pVal.Value = allow ? "true" : "false";
                cmd.Parameters.Add(pVal);

                var pMdf = cmd.CreateParameter();
                pMdf.ParameterName = "@MdfBy";
                pMdf.Value = (object)modifiedBy ?? DBNull.Value;
                cmd.Parameters.Add(pMdf);

                cmd.ExecuteNonQuery();
            }
            finally
            {
                if (shouldClose) conn.Close();
            }
        }

        #endregion

        /// <summary>
        /// Creates a configured SmtpClient from the given SysConfig and decrypted password.
        /// </summary>
        public SmtpClient CreateSmtpClient(SysConfig sysConfig, string decryptedPwd)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ServicePointManager.ServerCertificateValidationCallback = (sender, cert, chain, sslPolicyErrors) => true;

            int port = sysConfig.Port > 0 ? sysConfig.Port : 587;
            string smtpKey = $"{sysConfig.Server}:{port}:{sysConfig.ServiceAcct}";
            if (!string.Equals(_lastSmtpKey, smtpKey, StringComparison.OrdinalIgnoreCase))
            {
                _lastSmtpKey = smtpKey;
                _preferPowerShellFallback = false;
            }

            var client = new SmtpClient(sysConfig.Server, port)
            {
                Timeout = 15000,
                DeliveryMethod = SmtpDeliveryMethod.Network
            };

            if (!string.IsNullOrEmpty(sysConfig.ServiceAcct) && !string.IsNullOrEmpty(decryptedPwd))
            {
                client.Credentials = new NetworkCredential(sysConfig.ServiceAcct, decryptedPwd);
                client.UseDefaultCredentials = false;
            }
            else
            {
                client.UseDefaultCredentials = true;
            }

            if (port == 587 || port == 465)
            {
                client.EnableSsl = true;
            }

            return client;
        }

        /// <summary>
        /// Resolves the sender email address and decrypted SMTP password from SysConfig.
        /// </summary>
        public (SysConfig Config, string FromEmail, string DecryptedPwd) GetResolvedEmailConfig(string overrideFromEmail = null)
        {
            SysConfig cfg = GetSysCongif().FirstOrDefault();
            if (cfg == null) return (null, null, null);

            string resolvedFrom = string.IsNullOrEmpty(overrideFromEmail) ? cfg.FromEmail : overrideFromEmail;
            if (string.IsNullOrEmpty(resolvedFrom) && !string.IsNullOrEmpty(cfg.ServiceAcct))
            {
                resolvedFrom = cfg.ServiceAcct;
            }

            string decryptedPwd = (!string.IsNullOrEmpty(cfg.ServiceAcct) && !string.IsNullOrEmpty(cfg.ServiceAcctPwd))
                ? qHRM.SharedSysFuncs.CryptoSecurityHelper.Decrypt(cfg.ServiceAcctPwd)
                : null;

            return (cfg, resolvedFrom?.Trim(), decryptedPwd);
        }

        /// <summary>
        /// Sends an email using an existing SmtpClient session for high-throughput batch dispatch.
        /// Returns 1 on success, 0 on failure (rethrows SmtpException/IOException if caller wants to reconnect).
        /// </summary>
        public async Task<int> SendWithClientAsync(SmtpClient client, SysConfig cfg, string fromEmail, string decryptedPwd, string toEmail, string subject, string message, string filepath, bool allowFallback = true)
        {
            if (string.IsNullOrWhiteSpace(toEmail) || cfg == null) return 0;
            string cleanTo = toEmail.Trim();

            try
            {
                MailAddress fromAddr = new MailAddress(fromEmail, "qHR System");
                MailAddress toAddr = new MailAddress(cleanTo);
                using (MailMessage msg = new MailMessage(fromAddr, toAddr))
                {
                    msg.Body = message;
                    msg.Subject = subject;
                    msg.IsBodyHtml = true;

                    if (!string.IsNullOrEmpty(filepath) && System.IO.File.Exists(filepath))
                    {
                        msg.Attachments.Add(new Attachment(filepath));
                    }

                    await client.SendMailAsync(msg);
                    Console.WriteLine($"[EMAIL SUCCESS] Email successfully sent to {cleanTo}");
                    return 1;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[EMAIL ERROR] SmtpClient failed for {cleanTo}: {ex.Message}");
                    if (allowFallback && RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                    {
                        try
                        {
                            int psRes = await Task.Run(() => SendViaWindowsPowerShell(
                                cfg.Server,
                                cfg.Port > 0 ? cfg.Port : 587,
                                cfg.ServiceAcct,
                                decryptedPwd,
                                fromEmail,
                                cleanTo,
                                subject,
                                message,
                                filepath));
                            if (psRes == 1)
                            {
                                _preferPowerShellFallback = true;
                                return 1;
                            }
                        }
                        catch (Exception ex2)
                        {
                            Console.WriteLine($"[EMAIL FALLBACK ERROR] {ex2.Message}");
                        }
                    }
                return 0;
            }
        }

        public async Task<int> SendEmailNotificationAsync(string toEmail, string fromEmail, string subject, string message, string filepath)
        {
            if (string.IsNullOrWhiteSpace(toEmail)) return 0;

            try
            {
                var (cfg, resolvedFrom, decryptedPwd) = GetResolvedEmailConfig(fromEmail);
                if (cfg == null) return 0;

                using (SmtpClient client = CreateSmtpClient(cfg, decryptedPwd))
                {
                    Console.WriteLine($"[EMAIL ATTEMPT] Sending email to {toEmail} from {resolvedFrom} via {cfg.Server}:{cfg.Port} (SSL={client.EnableSsl}, Auth={!string.IsNullOrEmpty(cfg.ServiceAcct)})");
                    return await SendWithClientAsync(client, cfg, resolvedFrom, decryptedPwd, toEmail, subject, message, filepath, allowFallback: true);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[EMAIL CRITICAL ERROR]: {ex.Message}");
                return 0;
            }
        }

        public int SendEmailNotification(string toEmail, string fromEmail, string subject, string message, string filepath)
        {
            return SendEmailNotificationAsync(toEmail, fromEmail, subject, message, filepath).GetAwaiter().GetResult();
        }

        public static int SendViaWindowsPowerShell(string server, int port, string user, string pwd, string fromEmail, string toEmail, string subject, string body, string filepath)
        {
            try
            {
                var payload = new
                {
                    Server = server,
                    Port = port,
                    User = user,
                    Password = pwd,
                    From = fromEmail,
                    To = toEmail,
                    Subject = subject,
                    Body = body,
                    Attachment = filepath
                };
                string json = JsonSerializer.Serialize(payload);
                string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));

                string script = $@"
$raw = [System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('{b64}'))
$data = ConvertFrom-Json $raw

[System.Net.ServicePointManager]::ServerCertificateValidationCallback = {{ $true }}
$client = New-Object System.Net.Mail.SmtpClient($data.Server, [int]$data.Port)
if (![string]::IsNullOrEmpty($data.User) -and ![string]::IsNullOrEmpty($data.Password)) {{
    $client.Credentials = New-Object System.Net.NetworkCredential($data.User, $data.Password)
    $client.UseDefaultCredentials = $false
}} else {{
    $client.UseDefaultCredentials = $true
}}
$client.DeliveryMethod = [System.Net.Mail.SmtpDeliveryMethod]::Network
if ([int]$data.Port -eq 587 -or [int]$data.Port -eq 465) {{
    $client.EnableSsl = $true
}}

$mail = New-Object System.Net.Mail.MailMessage
$mail.From = New-Object System.Net.Mail.MailAddress($data.From, 'qHR System')
$mail.To.Add($data.To)
$mail.Subject = $data.Subject
$mail.Body = $data.Body
$mail.IsBodyHtml = $true
if (![string]::IsNullOrEmpty($data.Attachment) -and (Test-Path $data.Attachment)) {{
    $mail.Attachments.Add((New-Object System.Net.Mail.Attachment($data.Attachment)))
}}

$client.Send($mail)
$mail.Dispose()
$client.Dispose()
Write-Output 'DISPATCH_OK'
";

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -Command -",
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null) return 0;

                proc.StandardInput.WriteLine(script);
                proc.StandardInput.Close();

                string output = proc.StandardOutput.ReadToEnd();
                string error = proc.StandardError.ReadToEnd();
                proc.WaitForExit(30000);

                if (output.Contains("DISPATCH_OK"))
                {
                    return 1;
                }
                if (!string.IsNullOrWhiteSpace(error))
                {
                    Console.WriteLine($"[POWERSHELL DISPATCH ERROR]: {error.Trim()}");
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[POWERSHELL DISPATCH EXCEPTION]: {ex.Message}");
                return 0;
            }
        }

        /// <summary>
        /// Dispatches a batch of emails inside a single PowerShell process reusing one warm SmtpClient session,
        /// avoiding per-email powershell.exe startup overhead when .NET SmtpClient requires Windows PowerShell fallback.
        /// </summary>
        public static Dictionary<int, int> SendBatchViaWindowsPowerShell(
            string server, int port, string user, string pwd, string fromEmail, List<BatchEmailItem> items)
        {
            var results = new Dictionary<int, int>();
            if (items == null || items.Count == 0) return results;

            string tempFile = Path.Combine(Path.GetTempPath(), $"qhrm_mail_batch_{Guid.NewGuid():N}.json");
            try
            {
                var payload = new
                {
                    Server = server,
                    Port = port > 0 ? port : 587,
                    User = user ?? "",
                    Password = pwd ?? "",
                    From = fromEmail ?? "",
                    Items = items
                };
                File.WriteAllText(tempFile, JsonSerializer.Serialize(payload), Encoding.UTF8);

                string safePath = tempFile.Replace("'", "''");
                string script = $@"
$ErrorActionPreference = 'Stop'
$data = Get-Content -LiteralPath '{safePath}' -Raw -Encoding UTF8 | ConvertFrom-Json
[System.Net.ServicePointManager]::ServerCertificateValidationCallback = {{ $true }}

function New-Smtp([object]$d) {{
    $c = New-Object System.Net.Mail.SmtpClient($d.Server, [int]$d.Port)
    $c.Timeout = 15000
    if (![string]::IsNullOrEmpty($d.User) -and ![string]::IsNullOrEmpty($d.Password)) {{
        $c.Credentials = New-Object System.Net.NetworkCredential($d.User, $d.Password)
        $c.UseDefaultCredentials = $false
    }} else {{
        $c.UseDefaultCredentials = $true
    }}
    $c.DeliveryMethod = [System.Net.Mail.SmtpDeliveryMethod]::Network
    if ([int]$d.Port -eq 587 -or [int]$d.Port -eq 465) {{ $c.EnableSsl = $true }}
    return $c
}}

$client = New-Smtp $data
$sentInSession = 0
foreach ($itm in $data.Items) {{
    try {{
        if ($sentInSession -ge 25) {{
            $client.Dispose()
            $client = New-Smtp $data
            $sentInSession = 0
        }}
        $mail = New-Object System.Net.Mail.MailMessage
        $mail.From = New-Object System.Net.Mail.MailAddress($data.From, 'qHR System')
        $mail.To.Add($itm.To)
        $mail.Subject = $itm.Subject
        $mail.Body = $itm.Body
        $mail.IsBodyHtml = $true
        if (![string]::IsNullOrEmpty($itm.Attachment) -and (Test-Path -LiteralPath $itm.Attachment)) {{
            $mail.Attachments.Add((New-Object System.Net.Mail.Attachment($itm.Attachment)))
        }}
        $client.Send($mail)
        $mail.Dispose()
        $sentInSession++
        Write-Output ('OK:' + $itm.Id)
    }} catch {{
        try {{ $mail.Dispose() }} catch {{}}
        try {{
            $client.Dispose()
            $client = New-Smtp $data
            $sentInSession = 0
        }} catch {{}}
        Write-Output ('ERR:' + $itm.Id)
    }}
}}
try {{ $client.Dispose() }} catch {{}}
";

                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -Command -",
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null) return results;

                proc.StandardInput.WriteLine(script);
                proc.StandardInput.Close();

                string output = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(Math.Max(30000, items.Count * 8000));

                foreach (var line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (line.StartsWith("OK:") && int.TryParse(line.Substring(3).Trim(), out int okId))
                        results[okId] = 1;
                    else if (line.StartsWith("ERR:") && int.TryParse(line.Substring(4).Trim(), out int errId))
                        results[errId] = 0;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[POWERSHELL BATCH DISPATCH EXCEPTION]: {ex.Message}");
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }

            return results;
        }
    }

}
