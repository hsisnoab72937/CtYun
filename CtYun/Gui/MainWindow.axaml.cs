using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using System.Collections.ObjectModel;

namespace CtYun.Gui;

public partial class MainWindow : Window
{
    private const int MaxLogLines = 500;

    private readonly ObservableCollection<string> logLines = new();
    private readonly ObservableCollection<string> keepAliveLines = new();

    private CancellationTokenSource runCts;
    private Task runningTask;

    private LoginInfo loginInfo;
    private Bitmap captchaBitmap;

    public MainWindow()
    {
        InitializeComponent();

        LogListBox.ItemsSource = logLines;
        KeepAliveListBox.ItemsSource = keepAliveLines;

        UseCacheCheckBox.IsChecked = true;

        Closed += (_, _) =>
        {
            StopIfRunning();
            captchaBitmap?.Dispose();
        };
    }

    private async void StartButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (runCts != null)
        {
            AppendLog("已在运行。");
            return;
        }

        StartButton.IsEnabled = false;
        try
        {
            await StartAsync();
        }
        finally
        {
            if (runCts == null)
            {
                StartButton.IsEnabled = true;
            }
        }
    }

    private async Task StartAsync()
    {
        var useCache = UseCacheCheckBox.IsChecked == true;
        var connectText = string.Empty;

        if (useCache && File.Exists("connect.txt"))
        {
            connectText = await File.ReadAllTextAsync("connect.txt");
        }

        var hasValidCache = !string.IsNullOrEmpty(connectText) && !connectText.Contains("\"desktopInfo\":null");

        if (!hasValidCache)
        {
            var user = UserTextBox.Text?.Trim();
            var pwd = PasswordTextBox.Text ?? string.Empty;

            if (string.IsNullOrWhiteSpace(user))
            {
                AppendLog("请输入账号。");
                return;
            }

            if (string.IsNullOrWhiteSpace(pwd))
            {
                AppendLog("请输入密码。");
                return;
            }

            loginInfo = new LoginInfo
            {
                DeviceType = "60",
                DeviceCode = $"web_{AppUtils.GenerateRandomString(32)}",
                Version = "1020700001",
                UserPhone = user,
                Password = AppUtils.ComputeSha256Hash(pwd)
            };

            var api = new CtYunApi(loginInfo);

            if (string.IsNullOrWhiteSpace(CaptchaTextBox.Text))
            {
                AppendLog("需要验证码登录：正在获取验证码，请填写后再次点击启动。");
                await RefreshCaptchaAsync(api);
                return;
            }

            var captchaCode = CaptchaTextBox.Text.Trim();
            AppendLog("开始登录...");
            var ok = await api.LoginAsync(captchaCode);
            if (!ok)
            {
                AppendLog("登录失败：验证码或账号密码错误。已刷新验证码，请重新输入。");
                CaptchaTextBox.Text = string.Empty;
                await RefreshCaptchaAsync(api);
                return;
            }

            AppendLog("登录成功。");

            loginInfo.DesktopId = await api.GetLlientListAsync();
            if (string.IsNullOrWhiteSpace(loginInfo.DesktopId))
            {
                AppendLog("获取设备信息失败。");
                return;
            }

            connectText = await api.ConnectAsync();
            await File.WriteAllTextAsync("connect.txt", connectText);
        }
        else
        {
            AppendLog("使用 connect.txt 缓存连接。");
        }

        if (!ConnectSession.TryCreate(connectText, out var session, out var error))
        {
            AppendLog(error);
            return;
        }

        runCts = new CancellationTokenSource();
        var currentCts = runCts;
        StopButton.IsEnabled = true;

        var service = new WebSocketKeepAliveService(AppendLog, AppendKeepAlive);
        runningTask = Task.Run(() => service.RunAsync(session, currentCts.Token));
        _ = runningTask.ContinueWith(t =>
        {
            try
            {
                currentCts.Dispose();
            }
            catch
            {
            }

            if (t.IsFaulted && t.Exception != null)
            {
                AppendLog("运行异常：" + t.Exception.GetBaseException().Message);
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(runCts, currentCts))
                {
                    runCts = null;
                    StopButton.IsEnabled = false;
                    StartButton.IsEnabled = true;
                    AppendLog("连接已结束。");
                }
            });
        });

        AppendLog("已启动，开始保活...");
    }

    private void StopButton_OnClick(object sender, RoutedEventArgs e)
    {
        StopIfRunning();
    }

    private async void StopIfRunning()
    {
        var cts = runCts;
        if (cts == null)
        {
            return;
        }

        runCts = null;
        StopButton.IsEnabled = false;

        try
        {
            cts.Cancel();
        }
        catch
        {
        }

        try
        {
            if (runningTask != null)
            {
                await runningTask;
            }
        }
        catch
        {
        }

        try
        {
            cts.Dispose();
        }
        catch
        {
        }

        runningTask = null;
        StartButton.IsEnabled = true;
        AppendLog("已停止。");
    }

    private async void RefreshCaptchaButton_OnClick(object sender, RoutedEventArgs e)
    {
        var user = UserTextBox.Text?.Trim();
        var pwd = PasswordTextBox.Text ?? string.Empty;

        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pwd))
        {
            AppendLog("请先填写账号和密码。");
            return;
        }

        loginInfo ??= new LoginInfo
        {
            DeviceType = "60",
            DeviceCode = $"web_{AppUtils.GenerateRandomString(32)}",
            Version = "1020700001"
        };

        loginInfo.UserPhone = user;
        loginInfo.Password = AppUtils.ComputeSha256Hash(pwd);

        var api = new CtYunApi(loginInfo);
        await RefreshCaptchaAsync(api);
    }

    private async Task RefreshCaptchaAsync(CtYunApi api)
    {
        try
        {
            var imgBytes = await api.GetCaptchaImageAsync();

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                captchaBitmap?.Dispose();
                using var ms = new MemoryStream(imgBytes);
                captchaBitmap = new Bitmap(ms);
                CaptchaImage.Source = captchaBitmap;
            });
        }
        catch (Exception ex)
        {
            AppendLog("验证码获取错误：" + ex.Message);
        }
    }

    private void ClearLogsButton_OnClick(object sender, RoutedEventArgs e)
    {
        logLines.Clear();
    }

    private void AppendLog(string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var line = FormatLine(message);
            logLines.Add(line);
            TrimTo(logLines, MaxLogLines);

            if (logLines.Count > 0)
            {
                LogListBox.ScrollIntoView(logLines[^1]);
            }
        });
    }

    private void AppendKeepAlive(string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var line = FormatLine(message);
            keepAliveLines.Add(line);
            TrimTo(keepAliveLines, 3);

            if (keepAliveLines.Count > 0)
            {
                KeepAliveListBox.ScrollIntoView(keepAliveLines[^1]);
            }
        });
    }

    private static void TrimTo(ObservableCollection<string> list, int max)
    {
        while (list.Count > max)
        {
            list.RemoveAt(0);
        }
    }

    private static string FormatLine(string message)
    {
        if (message == null)
        {
            return string.Empty;
        }

        message = message.Replace("\r", " ").Replace("\n", " ");
        if (message.Length > 600)
        {
            message = message.Substring(0, 600) + "...";
        }

        return $"{DateTime.Now:HH:mm:ss} {message}";
    }
}
