using System;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 联机设置：关闭 / 作为主机 / 加入主机，含地址与端口。
    /// 只负责收集参数；真正生效在载入 ROM 时（核心选项必须在 load_game 前设置）。
    /// </summary>
    internal sealed class LinkForm : Form
    {
        private RadioButton _rbOff;
        private RadioButton _rbHost;
        private RadioButton _rbJoin;
        private TextBox _address;
        private NumericUpDown _port;
        private Label _addressLabel;
        private Label _portLabel;

        public LinkMode ResultMode { get; private set; }
        public string ResultAddress { get; private set; }
        public int ResultPort { get; private set; }

        public LinkForm(LinkMode mode, string address, int port)
        {
            ResultMode = mode;
            ResultAddress = string.IsNullOrEmpty(address) ? LinkConfig.DefaultAddress : address;
            ResultPort = port <= 0 || port > 65535 ? LinkConfig.DefaultPort : port;

            Text = "联机设置";
            ClientSize = new Size(560, 356);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = SystemColors.Control;
            Font = new Font("Microsoft YaHei", 9f);

            Label lblHint = new Label();
            lblHint.Text = "两台 RetroTool 各载入同一个游戏：一台选“作为主机”，另一台填主机地址后选“加入”。\r\n" +
                           "本机双开默认走共享内存锁步；跨设备填主机的局域网 IP（防火墙放行端口）。\r\n" +
                           "改动会在重新载入 ROM 后生效。加入方的存档自动用 _P2 后缀，不会覆盖主机的存档。";
            lblHint.SetBounds(16, 8, 528, 58);
            Controls.Add(lblHint);

            GroupBox group = new GroupBox();
            group.Text = "联机方式";
            group.SetBounds(16, 68, 528, 146);
            Controls.Add(group);

            _rbOff = new RadioButton();
            _rbOff.Text = "关闭（单人游戏）";
            _rbOff.SetBounds(18, 26, 300, 24);
            _rbOff.Checked = (mode == LinkMode.Off);
            _rbOff.CheckedChanged += delegate { UpdateEnabled(); };
            group.Controls.Add(_rbOff);

            _rbHost = new RadioButton();
            _rbHost.Text = "作为主机（等待对方加入）";
            _rbHost.SetBounds(18, 56, 300, 24);
            _rbHost.Checked = (mode == LinkMode.Host);
            _rbHost.CheckedChanged += delegate { UpdateEnabled(); };
            group.Controls.Add(_rbHost);

            _rbJoin = new RadioButton();
            _rbJoin.Text = "加入主机";
            _rbJoin.SetBounds(18, 86, 110, 24);
            _rbJoin.Checked = (mode == LinkMode.Join);
            _rbJoin.CheckedChanged += delegate { UpdateEnabled(); };
            group.Controls.Add(_rbJoin);

            _addressLabel = new Label();
            _addressLabel.Text = "地址";
            _addressLabel.SetBounds(140, 90, 40, 22);
            group.Controls.Add(_addressLabel);

            _address = new TextBox();
            _address.Text = this.ResultAddress;
            _address.SetBounds(182, 88, 330, 24);
            group.Controls.Add(_address);

            _portLabel = new Label();
            _portLabel.Text = "端口";
            _portLabel.SetBounds(18, 118, 40, 22);
            group.Controls.Add(_portLabel);

            _port = new NumericUpDown();
            _port.Minimum = 1;
            _port.Maximum = 65535;
            _port.Value = this.ResultPort;
            _port.SetBounds(62, 116, 92, 24);
            group.Controls.Add(_port);

            Label lblLocal = new Label();
            lblLocal.Text = "本机局域网地址：" + LocalAddresses() + "\r\n（局域网联机时，对方在“地址”里填这一项）";
            lblLocal.SetBounds(16, 222, 528, 44);
            Controls.Add(lblLocal);

            Label lblSuffix = new Label();
            lblSuffix.Text = "提示：同一台电脑也可以联机，主机用默认地址，加入方填 127.0.0.1；先开主机，再开加入方。";
            lblSuffix.SetBounds(16, 270, 528, 24);
            Controls.Add(lblSuffix);

            Button btnOk = new Button();
            btnOk.Text = "确定";
            btnOk.SetBounds(366, 308, 84, 32);
            btnOk.Click += delegate
            {
                if (_rbHost.Checked)
                {
                    ResultMode = LinkMode.Host;
                }
                else if (_rbJoin.Checked)
                {
                    ResultMode = LinkMode.Join;
                }
                else
                {
                    ResultMode = LinkMode.Off;
                }

                string a = _address.Text.Trim();
                ResultAddress = a.Length == 0 ? LinkConfig.DefaultAddress : a;
                ResultPort = (int)_port.Value;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(btnOk);

            Button btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.SetBounds(460, 308, 84, 32);
            btnCancel.DialogResult = DialogResult.Cancel;
            Controls.Add(btnCancel);

            AcceptButton = btnOk;
            CancelButton = btnCancel;

            UpdateEnabled();
            Dpi.ScaleForm(this);
        }

        private void UpdateEnabled()
        {
            bool join = _rbJoin.Checked;
            _address.Enabled = join;
            _addressLabel.Enabled = join;
            _port.Enabled = _rbHost.Checked || join;
            _portLabel.Enabled = _port.Enabled;
        }

        /// <summary>列出本机 IPv4 地址，方便局域网联机时告诉对方填哪个。</summary>
        private static string LocalAddresses()
        {
            try
            {
                IPAddress[] addrs = Dns.GetHostAddresses(Dns.GetHostName());
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < addrs.Length; i++)
                {
                    if (addrs[i].AddressFamily != AddressFamily.InterNetwork) continue;
                    if (IPAddress.IsLoopback(addrs[i])) continue;
                    if (sb.Length > 0) sb.Append(" / ");
                    sb.Append(addrs[i].ToString());
                }
                return sb.Length == 0 ? "（没有检测到）" : sb.ToString();
            }
            catch
            {
                return "（读取失败）";
            }
        }
    }
}
