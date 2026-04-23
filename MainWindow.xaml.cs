using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.IO;
using System.Threading.Tasks;

namespace ffs
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private FileServer _server;
        private string _storagePath;
        private System.Windows.Forms.NotifyIcon _notifyIcon = null!;

        public MainWindow()
        {
            InitializeComponent();
            
            _storagePath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Storage");
            if (!Directory.Exists(_storagePath))
            {
                Directory.CreateDirectory(_storagePath);
            }
            
            PathTextBlock.Text = _storagePath;
            
            _server = new FileServer(9520, _storagePath);
            _server.OnLog += (msg) => Dispatcher.Invoke(() => AddLog(msg));
            
            InitializeNotifyIcon();
            
            Task.Run(() => _server.StartAsync());
            
            Closing += MainWindow_Closing;
        }

        private void AddLog(string message)
        {
            LogTextBox.AppendText(message + Environment.NewLine);
            LogTextBox.ScrollToEnd();
        }

        private void CopyUrl_Click(object sender, RoutedEventArgs e)
        {
            System.Windows.Clipboard.SetText(UrlTextBlock.Text);
            System.Windows.MessageBox.Show("访问地址已复制到剪贴板");
        }

        private void InitializeNotifyIcon()
        {
            var iconPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
            var icon = new System.Drawing.Icon(iconPath);
            
            _notifyIcon = new System.Windows.Forms.NotifyIcon
            {
                Icon = icon,
                Visible = true,
                Text = "企业级文件服务中心"
            };

            var contextMenu = new System.Windows.Forms.ContextMenuStrip();
            contextMenu.Items.Add("显示主界面", null!, (s, e) => { Show(); WindowState = WindowState.Normal; Activate(); });
            contextMenu.Items.Add("打开存储目录", null!, (s, e) => OpenDirectory_Click(null!, null!));
            contextMenu.Items.Add("-");
            contextMenu.Items.Add("退出程序", null!, (s, e) => { _server.Stop(); _notifyIcon.Dispose(); System.Windows.Application.Current.Shutdown(); });

            _notifyIcon.ContextMenuStrip = contextMenu;
            _notifyIcon.DoubleClick += (s, e) => { Show(); WindowState = WindowState.Normal; Activate(); };
        }

        private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            e.Cancel = true;
            Hide();
            _notifyIcon.ShowBalloonTip(2000, "服务正在运行", "程序已隐藏到托盘，双击托盘图标可重新显示。", System.Windows.Forms.ToolTipIcon.Info);
        }

        private void OpenDirectory_Click(object? sender, RoutedEventArgs? e)
        {
            try
            {
                System.Diagnostics.Process.Start("explorer.exe", _storagePath);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"无法打开目录: {ex.Message}");
            }
        }

        private void ChangeDirectory_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "选择文件存储目录",
                InitialDirectory = _storagePath
            };

            if (dialog.ShowDialog() == true)
            {
                _storagePath = dialog.FolderName;
                PathTextBlock.Text = _storagePath;
                _server.UpdateBaseDirectory(_storagePath);
            }
        }

        private void OpenBrowser_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "http://localhost:9520",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"无法打开浏览器: {ex.Message}");
            }
        }
    }
}