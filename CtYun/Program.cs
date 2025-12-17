using System.Diagnostics;
using System.Reflection;

namespace CtYun;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var forceCli = args.Any(a => a.Equals("--cli", StringComparison.OrdinalIgnoreCase));
        var forceGui = args.Any(a => a.Equals("--gui", StringComparison.OrdinalIgnoreCase));
        var useGui = !forceCli && (forceGui || !AppUtils.IsRunningInContainer());

        if (useGui)
        {
            Gui.GuiApp.Run(args);
            return;
        }

        RunCliAsync().GetAwaiter().GetResult();
    }

    private static async Task RunCliAsync()
    {
        Console.WriteLine($"v {Assembly.GetEntryAssembly()?.GetName().Version}");

        var connectText = "";
        var loginInfo = new LoginInfo
        {
            DeviceType = "60",
            DeviceCode = $"web_{AppUtils.GenerateRandomString(32)}",
            Version = "1020700001"
        };

        if (File.Exists("connect.txt") && Environment.GetEnvironmentVariable("LOAD_CACHE") == "1")
        {
            connectText = File.ReadAllText("connect.txt");
        }

        if (string.IsNullOrEmpty(connectText) || connectText.Contains("\"desktopInfo\":null"))
        {
            if (AppUtils.IsRunningInContainer())
            {
                loginInfo.UserPhone = Environment.GetEnvironmentVariable("APP_USER");
                loginInfo.Password = AppUtils.ComputeSha256Hash(Environment.GetEnvironmentVariable("APP_PASSWORD"));

                if (string.IsNullOrEmpty(loginInfo.UserPhone) || string.IsNullOrEmpty(loginInfo.Password))
                {
                    Console.WriteLine("错误：必须设置环境变量 APP_USER 和 APP_PASSWORD");
                    return;
                }

                if (Console.IsInputRedirected)
                {
                    Console.WriteLine("错误：当前环境无法交互输入验证码。建议先在可交互环境登录一次生成 connect.txt，然后在容器中设置 LOAD_CACHE=1 使用缓存。");
                    return;
                }
            }
            else
            {
                Console.Write("请输入账号：");
                loginInfo.UserPhone = Console.ReadLine();

                Console.Write("请输入密码：");
                loginInfo.Password = AppUtils.ComputeSha256Hash(ReadPassword());
            }

            for (int i = 0; i < 3; i++)
            {
                var cyApi = new CtYunApi(loginInfo);
                var captchaCode = await PromptCaptchaFromConsoleAsync(cyApi);
                if (string.IsNullOrWhiteSpace(captchaCode))
                {
                    Console.WriteLine("验证码为空，重试...");
                    continue;
                }

                if (!await cyApi.LoginAsync(captchaCode))
                {
                    Console.WriteLine($"登录失败，重试第{i + 1}次。");
                    continue;
                }

                Console.WriteLine("登录成功.");
                loginInfo.DesktopId = await cyApi.GetLlientListAsync();
                if (string.IsNullOrWhiteSpace(loginInfo.DesktopId))
                {
                    Console.WriteLine("获取设备信息失败，重试...");
                    continue;
                }

                connectText = await cyApi.ConnectAsync();
                File.WriteAllText("connect.txt", connectText);
                break;
            }

            if (string.IsNullOrEmpty(connectText) || connectText.Contains("\"desktopInfo\":null"))
            {
                Console.WriteLine("登录异常..connectText获取错误，检查电脑是否开机。");
                return;
            }
        }

        Console.WriteLine("connect信息：" + connectText);

        if (!ConnectSession.TryCreate(connectText, out var session, out var error))
        {
            Console.WriteLine(error);
            return;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        var service = new WebSocketKeepAliveService(Console.WriteLine, _ => { });
        await service.RunAsync(session, cts.Token);
    }

    private static async Task<string> PromptCaptchaFromConsoleAsync(CtYunApi api)
    {
        try
        {
            var img = await api.GetCaptchaImageAsync();
            var filePath = Path.GetFullPath("captcha.png");
            File.WriteAllBytes(filePath, img);

            Console.WriteLine($"验证码图片已保存：{filePath}");
            TryOpenCaptcha(filePath);

            Console.Write("请输入验证码：");
            return Console.ReadLine();
        }
        catch (Exception ex)
        {
            Console.WriteLine("验证码获取错误：" + ex.Message);
            return string.Empty;
        }
    }

    private static void TryOpenCaptcha(string filePath)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
            }
        }
        catch
        {
        }
    }

    private static string ReadPassword()
    {
        var password = new StringWriter();
        ConsoleKeyInfo key;

        do
        {
            key = Console.ReadKey(true);

            if (key.Key != ConsoleKey.Enter && key.Key != ConsoleKey.Backspace)
            {
                password.Write(key.KeyChar);
                Console.Write("*");
            }
            else if (key.Key == ConsoleKey.Backspace && password.ToString().Length > 0)
            {
                password.GetStringBuilder().Remove(password.ToString().Length - 1, 1);
                Console.Write("\b \b");
            }
        } while (key.Key != ConsoleKey.Enter);

        Console.WriteLine();
        return password.ToString();
    }
}
