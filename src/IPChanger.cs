// IP Changer - portable Windows IPv4 settings tool
// Build: build.ps1 (uses the .NET Framework 4 csc.exe that ships with Windows)
// NOTE: written for the C# 5 compiler (no string interpolation, no ?. operator).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("IP Changer")]
[assembly: System.Reflection.AssemblyProduct("IP Changer")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace IPChanger
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    internal class AdapterItem
    {
        public NetworkInterface Nic;
        public override string ToString()
        {
            string state = Nic.OperationalStatus == OperationalStatus.Up ? "연결됨" : "끊김";
            return Nic.Name + "  [" + state + "]  - " + Nic.Description;
        }
    }

    internal class Profile
    {
        public string Name = "";
        public bool Dhcp;
        public string Ip = "", Mask = "", Gateway = "", Dns1 = "", Dns2 = "";
        public override string ToString() { return Name; }
    }

    internal class MainForm : Form
    {
        private ComboBox cboAdapter, cboProfile;
        private Label lblCurrent;
        private RadioButton rbDhcp, rbStatic;
        private TextBox txtIp, txtMask, txtGw, txtDns1, txtDns2, txtLog;
        private Button btnApply, btnRefresh, btnSaveProfile, btnDeleteProfile;
        private readonly List<Profile> profiles = new List<Profile>();

        private static readonly string ProfilePath = Path.Combine(
            Path.GetDirectoryName(Application.ExecutablePath), "IPChanger_profiles.ini");

        public MainForm()
        {
            Text = "IP Changer";
            Font = new Font("맑은 고딕", 9F);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(560, 600);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            int y = 12;
            Controls.Add(MakeLabel("네트워크 어댑터", 12, y + 4));
            cboAdapter = new ComboBox { Left = 120, Top = y, Width = 340, DropDownStyle = ComboBoxStyle.DropDownList };
            cboAdapter.SelectedIndexChanged += delegate { ShowCurrent(); };
            Controls.Add(cboAdapter);
            btnRefresh = new Button { Text = "새로고침", Left = 468, Top = y - 1, Width = 80, Height = 25 };
            btnRefresh.Click += delegate { LoadAdapters(); };
            Controls.Add(btnRefresh);

            y += 34;
            var grpCur = new GroupBox { Text = "현재 설정", Left = 12, Top = y, Width = 536, Height = 110 };
            lblCurrent = new Label { Left = 10, Top = 20, Width = 516, Height = 84 };
            grpCur.Controls.Add(lblCurrent);
            Controls.Add(grpCur);

            y += 120;
            Controls.Add(MakeLabel("프로필", 12, y + 4));
            cboProfile = new ComboBox { Left = 120, Top = y, Width = 220, DropDownStyle = ComboBoxStyle.DropDownList };
            cboProfile.SelectedIndexChanged += delegate { LoadProfileToFields(); };
            Controls.Add(cboProfile);
            btnSaveProfile = new Button { Text = "프로필 저장", Left = 348, Top = y - 1, Width = 96, Height = 25 };
            btnSaveProfile.Click += delegate { SaveCurrentAsProfile(); };
            Controls.Add(btnSaveProfile);
            btnDeleteProfile = new Button { Text = "프로필 삭제", Left = 452, Top = y - 1, Width = 96, Height = 25 };
            btnDeleteProfile.Click += delegate { DeleteProfile(); };
            Controls.Add(btnDeleteProfile);

            y += 34;
            var grpNew = new GroupBox { Text = "새 설정", Left = 12, Top = y, Width = 536, Height = 200 };
            rbDhcp = new RadioButton { Text = "자동으로 IP 받기 (DHCP)", Left = 12, Top = 22, Width = 200 };
            rbStatic = new RadioButton { Text = "고정 IP 사용", Left = 230, Top = 22, Width = 150, Checked = true };
            rbDhcp.CheckedChanged += delegate { UpdateFieldState(); };
            grpNew.Controls.Add(rbDhcp);
            grpNew.Controls.Add(rbStatic);

            int fy = 54;
            txtIp = AddField(grpNew, "IP 주소", ref fy, "예: 192.168.0.100");
            txtMask = AddField(grpNew, "서브넷 마스크", ref fy, "예: 255.255.255.0 또는 24");
            txtGw = AddField(grpNew, "기본 게이트웨이", ref fy, "비워두면 게이트웨이 없음");
            txtDns1 = AddField(grpNew, "기본 DNS", ref fy, "선택");
            txtDns2 = AddField(grpNew, "보조 DNS", ref fy, "선택");
            Controls.Add(grpNew);

            y += 210;
            btnApply = new Button { Text = "적용", Left = 12, Top = y, Width = 536, Height = 36,
                Font = new Font("맑은 고딕", 10F, FontStyle.Bold) };
            btnApply.Click += delegate { Apply(); };
            Controls.Add(btnApply);
            AcceptButton = btnApply;

            y += 44;
            txtLog = new TextBox { Left = 12, Top = y, Width = 536, Height = ClientSize.Height - y - 12,
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window,
                Font = new Font("Consolas", 8.5F) };
            Controls.Add(txtLog);

            LoadProfiles();
            LoadAdapters();
            UpdateFieldState();
            Log("준비됨. 프로필 파일: " + ProfilePath);
        }

        private static Label MakeLabel(string text, int x, int y)
        {
            return new Label { Text = text, Left = x, Top = y, AutoSize = true };
        }

        private static TextBox AddField(Control parent, string label, ref int y, string hint)
        {
            parent.Controls.Add(MakeLabel(label, 12, y + 3));
            var tb = new TextBox { Left = 120, Top = y, Width = 170 };
            parent.Controls.Add(tb);
            parent.Controls.Add(new Label { Text = hint, Left = 300, Top = y + 3, AutoSize = true, ForeColor = Color.Gray });
            y += 28;
            return tb;
        }

        private void UpdateFieldState()
        {
            bool st = rbStatic.Checked;
            foreach (var t in new[] { txtIp, txtMask, txtGw, txtDns1, txtDns2 }) t.Enabled = st;
        }

        private void Log(string msg)
        {
            txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + Environment.NewLine);
        }

        // ---------------- Adapters ----------------

        private void LoadAdapters()
        {
            string prev = cboAdapter.SelectedItem is AdapterItem ? ((AdapterItem)cboAdapter.SelectedItem).Nic.Id : null;
            cboAdapter.Items.Clear();
            var nics = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                         && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel
                         && n.Supports(NetworkInterfaceComponent.IPv4))
                .OrderBy(n => n.OperationalStatus == OperationalStatus.Up ? 0 : 1)
                .ThenBy(n => n.Name);
            foreach (var n in nics) cboAdapter.Items.Add(new AdapterItem { Nic = n });

            int sel = 0;
            for (int i = 0; i < cboAdapter.Items.Count; i++)
                if (((AdapterItem)cboAdapter.Items[i]).Nic.Id == prev) sel = i;
            if (cboAdapter.Items.Count > 0) cboAdapter.SelectedIndex = sel;
            else lblCurrent.Text = "IPv4 어댑터를 찾지 못했습니다.";
        }

        private NetworkInterface SelectedNic()
        {
            var item = cboAdapter.SelectedItem as AdapterItem;
            if (item == null) return null;
            // Re-query so the displayed values are fresh after a change.
            var fresh = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.Id == item.Nic.Id);
            return fresh ?? item.Nic;
        }

        private void ShowCurrent()
        {
            var nic = SelectedNic();
            if (nic == null) { lblCurrent.Text = ""; return; }
            try
            {
                var p = nic.GetIPProperties();
                var v4 = p.GetIPv4Properties();
                var addrs = p.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).ToList();
                string ip = string.Join(", ", addrs.Select(a => a.Address.ToString()).ToArray());
                string mask = string.Join(", ", addrs.Select(a => a.IPv4Mask == null ? "" : a.IPv4Mask.ToString()).ToArray());
                string gw = string.Join(", ", p.GatewayAddresses
                    .Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(g => g.Address.ToString()).ToArray());
                string dns = string.Join(", ", p.DnsAddresses
                    .Where(d => d.AddressFamily == AddressFamily.InterNetwork)
                    .Select(d => d.ToString()).ToArray());
                bool dhcp = v4 != null && v4.IsDhcpEnabled;

                lblCurrent.Text =
                    "방식:  " + (dhcp ? "DHCP (자동)" : "고정 IP") + "        상태: " + nic.OperationalStatus + "\r\n" +
                    "IP:  " + Dash(ip) + "\r\n" +
                    "서브넷:  " + Dash(mask) + "\r\n" +
                    "게이트웨이:  " + Dash(gw) + "\r\n" +
                    "DNS:  " + Dash(dns) + "        MAC: " + FormatMac(nic.GetPhysicalAddress());

                // Pre-fill the fields with the current values (only when no profile is chosen).
                if (cboProfile.SelectedIndex <= 0)
                {
                    rbDhcp.Checked = dhcp;
                    rbStatic.Checked = !dhcp;
                    txtIp.Text = addrs.Count > 0 ? addrs[0].Address.ToString() : "";
                    txtMask.Text = addrs.Count > 0 && addrs[0].IPv4Mask != null ? addrs[0].IPv4Mask.ToString() : "";
                    txtGw.Text = gw.Split(',')[0].Trim();
                    var dl = dns.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
                    txtDns1.Text = dl.Count > 0 ? dl[0] : "";
                    txtDns2.Text = dl.Count > 1 ? dl[1] : "";
                }
            }
            catch (Exception ex)
            {
                lblCurrent.Text = "정보를 읽지 못했습니다: " + ex.Message;
            }
        }

        private static string Dash(string s) { return string.IsNullOrEmpty(s) ? "-" : s; }

        private static string FormatMac(PhysicalAddress pa)
        {
            var b = pa.GetAddressBytes();
            if (b.Length == 0) return "-";
            return string.Join("-", b.Select(x => x.ToString("X2")).ToArray());
        }

        // ---------------- Validation ----------------

        private static bool IsIPv4(string s, out IPAddress addr)
        {
            addr = null;
            s = (s ?? "").Trim();
            var parts = s.Split('.');
            if (parts.Length != 4) return false;
            foreach (var p in parts)
            {
                int v;
                if (p.Length == 0 || p.Length > 3 || !int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out v) || v > 255)
                    return false;
            }
            return IPAddress.TryParse(s, out addr);
        }

        private static uint ToUInt(IPAddress a)
        {
            var b = a.GetAddressBytes();
            return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        }

        // Accepts "255.255.255.0", "24" or "/24"; returns dotted mask or null.
        private static string NormalizeMask(string s)
        {
            s = (s ?? "").Trim().TrimStart('/');
            int prefix;
            if (int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out prefix))
            {
                if (prefix < 1 || prefix > 32) return null;
                uint m = prefix == 32 ? 0xFFFFFFFF : ~(0xFFFFFFFFu >> prefix);
                return string.Format("{0}.{1}.{2}.{3}", m >> 24, (m >> 16) & 255, (m >> 8) & 255, m & 255);
            }
            IPAddress a;
            if (!IsIPv4(s, out a)) return null;
            uint v = ToUInt(a);
            if (v == 0) return null;
            uint inv = ~v;
            if ((inv & (inv + 1)) != 0) return null; // mask bits must be contiguous
            return a.ToString();
        }

        // ---------------- Apply ----------------

        private void Apply()
        {
            var nic = SelectedNic();
            if (nic == null) { MessageBox.Show(this, "어댑터를 선택하세요.", Text); return; }
            string name = nic.Name;
            var cmds = new List<string>();

            if (rbDhcp.Checked)
            {
                cmds.Add(string.Format("interface ipv4 set address name=\"{0}\" source=dhcp", name));
                cmds.Add(string.Format("interface ipv4 set dnsservers name=\"{0}\" source=dhcp", name));
            }
            else
            {
                IPAddress ip, gw = null, d1 = null, d2 = null;
                if (!IsIPv4(txtIp.Text, out ip)) { Warn("IP 주소 형식이 올바르지 않습니다.", txtIp); return; }
                string mask = NormalizeMask(txtMask.Text);
                if (mask == null) { Warn("서브넷 마스크가 올바르지 않습니다.\n예: 255.255.255.0 또는 24", txtMask); return; }
                if (txtGw.Text.Trim().Length > 0)
                {
                    if (!IsIPv4(txtGw.Text, out gw)) { Warn("게이트웨이 형식이 올바르지 않습니다.", txtGw); return; }
                    uint m = ToUInt(IPAddress.Parse(mask));
                    if ((ToUInt(ip) & m) != (ToUInt(gw) & m))
                    {
                        var r = MessageBox.Show(this, "게이트웨이가 IP와 같은 서브넷에 있지 않습니다.\n그래도 적용할까요?",
                            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                        if (r != DialogResult.Yes) return;
                    }
                }
                if (txtDns1.Text.Trim().Length > 0 && !IsIPv4(txtDns1.Text, out d1)) { Warn("기본 DNS 형식이 올바르지 않습니다.", txtDns1); return; }
                if (txtDns2.Text.Trim().Length > 0 && !IsIPv4(txtDns2.Text, out d2)) { Warn("보조 DNS 형식이 올바르지 않습니다.", txtDns2); return; }

                if (gw != null)
                    cmds.Add(string.Format("interface ipv4 set address name=\"{0}\" source=static address={1} mask={2} gateway={3} gwmetric=1",
                        name, ip, mask, gw));
                else
                    cmds.Add(string.Format("interface ipv4 set address name=\"{0}\" source=static address={1} mask={2} gateway=none",
                        name, ip, mask));

                if (d1 == null && d2 != null) { d1 = d2; d2 = null; }
                if (d1 != null)
                {
                    cmds.Add(string.Format("interface ipv4 set dnsservers name=\"{0}\" source=static address={1} register=primary validate=no", name, d1));
                    if (d2 != null)
                        cmds.Add(string.Format("interface ipv4 add dnsservers name=\"{0}\" address={1} index=2 validate=no", name, d2));
                }
                else
                {
                    cmds.Add(string.Format("interface ipv4 set dnsservers name=\"{0}\" source=static address=none", name));
                }
            }

            UseWaitCursor = true;
            btnApply.Enabled = false;
            Application.DoEvents();
            bool ok = true;
            try
            {
                foreach (var c in cmds)
                {
                    Log("netsh " + c);
                    string output;
                    int code = RunNetsh(c, out output);
                    if (output.Trim().Length > 0) Log("  " + output.Trim().Replace("\r\n", "\r\n  "));
                    // Keep going: e.g. "DHCP is already enabled" returns an error code
                    // but the DNS command after it still needs to run.
                    if (code != 0) { ok = false; Log("  -> 오류 (종료 코드 " + code + ")"); }
                }
            }
            finally
            {
                UseWaitCursor = false;
                btnApply.Enabled = true;
            }

            if (ok)
            {
                Log("적용 완료.");
                System.Threading.Thread.Sleep(1500); // let Windows settle before re-reading
            }
            else
            {
                MessageBox.Show(this, "일부 명령이 오류를 반환했습니다. 아래 로그를 확인하세요.\n" +
                    "(이미 DHCP인 상태에서 DHCP를 다시 켜는 경우 등은 무시해도 됩니다)", Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            int keep = cboProfile.SelectedIndex;
            cboProfile.SelectedIndex = 0; // let ShowCurrent refill the fields
            ShowCurrent();
            if (keep > 0) cboProfile.SelectedIndex = keep;
        }

        private void Warn(string msg, Control focus)
        {
            MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            focus.Focus();
        }

        private static int RunNetsh(string args, out string output)
        {
            var psi = new ProcessStartInfo("netsh.exe", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = OemEncoding(),
                StandardErrorEncoding = OemEncoding()
            };
            using (var p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd();
                string e = p.StandardError.ReadToEnd();
                p.WaitForExit();
                output = (o + e);
                return p.ExitCode;
            }
        }

        private static Encoding OemEncoding()
        {
            try { return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
            catch { return Encoding.Default; }
        }

        // ---------------- Profiles (INI next to the exe) ----------------

        private void LoadProfiles()
        {
            profiles.Clear();
            try
            {
                if (File.Exists(ProfilePath))
                {
                    Profile cur = null;
                    foreach (var raw in File.ReadAllLines(ProfilePath, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith(";")) continue;
                        if (line.StartsWith("[") && line.EndsWith("]"))
                        {
                            cur = new Profile { Name = line.Substring(1, line.Length - 2) };
                            profiles.Add(cur);
                            continue;
                        }
                        int eq = line.IndexOf('=');
                        if (cur == null || eq < 0) continue;
                        string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                        string v = line.Substring(eq + 1).Trim();
                        switch (k)
                        {
                            case "dhcp": cur.Dhcp = v == "1" || v.ToLowerInvariant() == "true"; break;
                            case "ip": cur.Ip = v; break;
                            case "mask": cur.Mask = v; break;
                            case "gateway": cur.Gateway = v; break;
                            case "dns1": cur.Dns1 = v; break;
                            case "dns2": cur.Dns2 = v; break;
                        }
                    }
                }
            }
            catch (Exception ex) { Log("프로필을 읽지 못했습니다: " + ex.Message); }
            RefreshProfileCombo(null);
        }

        private void RefreshProfileCombo(string select)
        {
            cboProfile.Items.Clear();
            cboProfile.Items.Add("(현재 설정)");
            int sel = 0;
            foreach (var p in profiles)
            {
                int i = cboProfile.Items.Add(p);
                if (p.Name == select) sel = i;
            }
            cboProfile.SelectedIndex = sel;
        }

        private void WriteProfiles()
        {
            var sb = new StringBuilder();
            sb.AppendLine("; IP Changer profiles");
            foreach (var p in profiles)
            {
                sb.AppendLine("[" + p.Name + "]");
                sb.AppendLine("dhcp=" + (p.Dhcp ? "1" : "0"));
                sb.AppendLine("ip=" + p.Ip);
                sb.AppendLine("mask=" + p.Mask);
                sb.AppendLine("gateway=" + p.Gateway);
                sb.AppendLine("dns1=" + p.Dns1);
                sb.AppendLine("dns2=" + p.Dns2);
                sb.AppendLine();
            }
            File.WriteAllText(ProfilePath, sb.ToString(), new UTF8Encoding(false));
        }

        private void LoadProfileToFields()
        {
            var p = cboProfile.SelectedItem as Profile;
            if (p == null) { ShowCurrent(); return; }
            rbDhcp.Checked = p.Dhcp;
            rbStatic.Checked = !p.Dhcp;
            txtIp.Text = p.Ip; txtMask.Text = p.Mask; txtGw.Text = p.Gateway;
            txtDns1.Text = p.Dns1; txtDns2.Text = p.Dns2;
        }

        private void SaveCurrentAsProfile()
        {
            var existing = cboProfile.SelectedItem as Profile;
            string name = Prompt("프로필 이름을 입력하세요:", existing != null ? existing.Name : "");
            if (string.IsNullOrEmpty(name)) return;
            name = name.Replace("[", "").Replace("]", "").Trim();
            if (name.Length == 0) return;

            var p = profiles.FirstOrDefault(x => x.Name == name);
            if (p == null) { p = new Profile { Name = name }; profiles.Add(p); }
            p.Dhcp = rbDhcp.Checked;
            p.Ip = txtIp.Text.Trim(); p.Mask = txtMask.Text.Trim(); p.Gateway = txtGw.Text.Trim();
            p.Dns1 = txtDns1.Text.Trim(); p.Dns2 = txtDns2.Text.Trim();
            try
            {
                WriteProfiles();
                Log("프로필 저장: " + name);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "프로필을 저장하지 못했습니다:\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            RefreshProfileCombo(name);
        }

        private void DeleteProfile()
        {
            var p = cboProfile.SelectedItem as Profile;
            if (p == null) return;
            if (MessageBox.Show(this, "'" + p.Name + "' 프로필을 삭제할까요?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            profiles.Remove(p);
            try { WriteProfiles(); Log("프로필 삭제: " + p.Name); }
            catch (Exception ex) { Log("프로필 저장 실패: " + ex.Message); }
            RefreshProfileCombo(null);
        }

        private string Prompt(string message, string def)
        {
            using (var f = new Form())
            {
                f.Text = Text;
                f.Font = Font;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MinimizeBox = f.MaximizeBox = false;
                f.ClientSize = new Size(320, 100);
                f.Controls.Add(new Label { Text = message, Left = 12, Top = 12, AutoSize = true });
                var tb = new TextBox { Left = 12, Top = 34, Width = 296, Text = def };
                f.Controls.Add(tb);
                var ok = new Button { Text = "확인", Left = 152, Top = 66, Width = 75, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "취소", Left = 233, Top = 66, Width = 75, DialogResult = DialogResult.Cancel };
                f.Controls.Add(ok); f.Controls.Add(cancel);
                f.AcceptButton = ok; f.CancelButton = cancel;
                return f.ShowDialog(this) == DialogResult.OK ? tb.Text : null;
            }
        }
    }
}
