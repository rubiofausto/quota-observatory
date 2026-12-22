using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;
using System;

internal static class Program
{
	public const string Title = "余量观测台";
	public const string EnglishTitle = "Quota Observatory";
	public static bool English;
	public static string Tr(string zh, string en) { return English ? en : zh; }

	public const string ProfileName = "QuotaPanel";

	private const string InstanceName = "Local\\QuotaObservatory.Panel.1";

	public const string OrbTitle = "余量观测台 · 悬浮球";

	private const int SwShow = 5;

	private const int SwRestore = 9;

	public static readonly int ActivateMessage = RegisterWindowMessage("QuotaObservatory.Panel.Activate.1");

	public static readonly int ExitMessage = RegisterWindowMessage("QuotaObservatory.Panel.Exit.1");

	[DllImport("user32.dll")]
	private static extern bool SetProcessDpiAwarenessContext(IntPtr context);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern IntPtr FindWindow(string cls, string name);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int RegisterWindowMessage(string name);

	[DllImport("user32.dll")]
	private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

	[DllImport("user32.dll")]
	private static extern bool IsIconic(IntPtr window);

	[DllImport("user32.dll")]
	private static extern bool ShowWindow(IntPtr window, int command);

	[DllImport("user32.dll")]
	private static extern bool AllowSetForegroundWindow(int processId);

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(IntPtr window);

	// Lets updates close a tray-hidden instance without killing it, which would leave its icon behind.
	private static bool ExitExisting()
	{
		using (Mutex mutex = new Mutex(false, InstanceName))
		{
			if (ExitMessage != 0) PostMessage(new IntPtr(0xffff), ExitMessage, IntPtr.Zero, IntPtr.Zero);
			try
			{
				return mutex.WaitOne(10000, false);
			}
			catch (AbandonedMutexException)
			{
				return true;
			}
		}
	}

	private static void ActivateExisting()
	{
		IntPtr intPtr = IntPtr.Zero;
		for (int i = 0; i < 5; i++)
		{
			intPtr = FindWindow(null, Title);
			if (intPtr == IntPtr.Zero) intPtr = FindWindow(null, EnglishTitle);
			if (intPtr != IntPtr.Zero)
			{
				break;
			}
			Thread.Sleep(100);
		}
		AllowSetForegroundWindow(-1);
		if (intPtr != IntPtr.Zero)
		{
			ShowWindow(intPtr, IsIconic(intPtr) ? 9 : 5);
			if (ActivateMessage != 0)
			{
				PostMessage(intPtr, ActivateMessage, IntPtr.Zero, IntPtr.Zero);
			}
			SetForegroundWindow(intPtr);
		}
		else
		{
			IntPtr intPtr2 = FindWindow(null, "余量观测台 · 悬浮球");
			if (intPtr2 != IntPtr.Zero)
			{
				ShowWindow(intPtr2, IsIconic(intPtr2) ? 9 : 5);
				SetForegroundWindow(intPtr2);
			}
		}
	}

	[STAThread]
	private static void Main(string[] args)
	{
		if (args.Length == 1 && args[0] == "--exit")
		{
			Environment.ExitCode = ExitExisting() ? 0 : 1;
			return;
		}
		int parent;
		if (args.Length == 2 && args[0] == "--wait" && int.TryParse(args[1], out parent))
		{
			try
			{
				using (Process previous = Process.GetProcessById(parent))
					if (!previous.WaitForExit(15000)) return;
			}
			catch (ArgumentException) { }
		}
		SetProcessDpiAwarenessContext(new IntPtr(-4));
		bool createdNew;
		using (Mutex mutex = new Mutex(true, InstanceName, out createdNew))
		{
			if (!createdNew)
			{
				bool flag = false;
				try
				{
					flag = mutex.WaitOne(700, false);
				}
				catch (AbandonedMutexException)
				{
					flag = true;
				}
				if (!flag)
				{
					ActivateExisting();
					return;
				}
			}
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);
			DesktopPreferences preferences = DesktopPreferences.Load();
			Screen screen = MonitorTarget.Find(preferences.monitor);
			if (screen == null)
			{
				screen = Screen.PrimaryScreen;
			}
			Application.Run(new PanelWindow(screen, !screen.Primary, preferences));
		}
	}
}

internal sealed class PanelWindow : Form
{
	private WebView2 browser = new WebView2();

	private readonly Timer timer = new Timer();

	private readonly Timer agentTimer = new Timer();

	private readonly Timer deviceBatteryTimer = new Timer();

	private readonly Timer matchRefreshTimer = new Timer();

	private readonly Timer liveMatchTimer = new Timer();

	private readonly DesktopPreferences preferences;

	private MatchSchedule matchSchedule;

	private bool updating;

	private readonly Timer updateTimer = new Timer();

	private DateTime lastUpdateCheck;

	private string newerVersion;

	private readonly Queue<Tuple<ScheduledMatch, bool>> matchNotices = new Queue<Tuple<ScheduledMatch, bool>>();

	private readonly Stopwatch lastWindowsMatchNotice = new Stopwatch();

	private MatchNotice matchNotice;

	private NotifyIcon tray;

	private bool exiting;

	private bool matchLight;

	private bool matchPageOpen;

	private bool deviceBatteryOpen;

	private bool readingDeviceBattery;

	private string lastAgent;

	private string orbPreferredAgent = "codex";

	private FloatingQuotaWindow floatingQuota;

	private readonly Timer accountDelay = new Timer();

	private readonly Timer sessionDelay = new Timer();

	private readonly HashSet<string> changedSessions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private FileSystemWatcher sessionWatcher;

	private SessionQuotaReader sessionReader;

	private bool readingSessions;

	private bool refreshAfterFetch;

	private Dictionary<string, object> currentQuota;

	private readonly QuotaCache codexHistory = CreateQuotaCache("codex");

	private readonly QuotaCache claudeHistory = CreateQuotaCache("claude");

	private readonly QuotaCache antigravityHistory = CreateQuotaCache("antigravity");

	private readonly QuotaCache grokHistory = CreateQuotaCache("grok");

	private DateTime lastQuotaAt;

	private FileSystemWatcher accountWatcher;

	private int accountRevision;

	private readonly Timer networkTimer = new Timer();

	private readonly Timer claudeTimer = new Timer();

	private readonly Timer claudeDelay = new Timer();

	private readonly ClaudeDesktopQuota claudeReader = new ClaudeDesktopQuota();

	private FileSystemWatcher claudeProfile;

	private FileSystemWatcher claudeUsageHistory;

	private FileSystemWatcher claudeCache;

	private FileSystemWatcher claudeSessions;

	private Dictionary<string, object> claudeQuota;

	private string claudeAccount;

	private string claudeJson;

	private DateTime claudeLastRead;

	private DateTime claudeLastCheck;

	private int claudeRevision;

	private bool readingClaude;

	private bool claudePending;

	private bool checkingClaudeCache;

	private readonly Timer antigravityTimer = new Timer();

	private readonly Timer antigravityDelay = new Timer();

	private FileSystemWatcher antigravitySessions;

	private FileSystemWatcher antigravityHub;

	private bool readingAntigravity;

	private bool antigravityPending;

	private int antigravityRevision;

	private DateTime antigravityLastRequest;

	private Dictionary<string, object> antigravityQuota;

	private readonly Timer grokTimer = new Timer();

	private readonly Timer grokDelay = new Timer();

	private FileSystemWatcher grokPersistence;

	private FileSystemWatcher grokLogin;

	private bool readingGrok;

	private bool grokPending;

	private int grokRevision;

	private Dictionary<string, object> grokQuota;

	private LanPreview preview;

	private readonly Timer lanTimer = new Timer();

	private bool checkingLan;

	private CoreWebView2Environment networkEnvironment;

	private bool readingResetForecast;

	private readonly Dictionary<string, Tuple<int, DateTime>> resetForecasts = new Dictionary<string, Tuple<int, DateTime>>();

	private bool checkingNetwork;

	private int networkCheckRevision;

	private Dictionary<string, object> mobileQuota;

	private readonly Dictionary<string, Dictionary<string, object>> mobileViews = new Dictionary<string, Dictionary<string, object>>();

	private string[] mobileAgentOrder;

	private Dictionary<string, object> mobileNetwork;

	private string mobileNetworkState;

	private object tabletNetworkScores;

	private Dictionary<string, object> tabletForecasts;

	private DateTime tabletMatchRefreshAt;

	private readonly string windowSizeFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuotaPanel", "window-size.txt");

	private readonly bool isFullscreen;

	private int fetchingRevision = -1;

	[DllImport("user32.dll")]
	private static extern IntPtr GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowText(IntPtr window, StringBuilder title, int capacity);

	private Size LoadSavedWindowSize()
	{
		try
		{
			if (File.Exists(windowSizeFile))
			{
				string[] array = File.ReadAllText(windowSizeFile, Encoding.UTF8).Trim().Split(',');
				int result;
				int result2;
				if (array.Length == 2 && int.TryParse(array[0], out result) && int.TryParse(array[1], out result2) && result >= 640 && result2 >= 480)
				{
					return new Size(result, result2);
				}
			}
		}
		catch
		{
		}
		return new Size(1400, 1060);
	}

	private void SaveWindowSize()
	{
		if (isFullscreen || base.WindowState != FormWindowState.Normal || base.Width < 640 || base.Height < 480)
		{
			return;
		}
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(windowSizeFile));
			File.WriteAllText(windowSizeFile, base.Width + "," + base.Height, Encoding.UTF8);
		}
		catch
		{
		}
	}

	private static QuotaCache CreateQuotaCache(string agent)
	{
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuotaPanel");
		return new QuotaCache(Path.Combine(path, "quota-history", agent + ".json"));
	}

	
	private static MatchSchedule CreateMatchSchedule()
	{
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuotaPanel");
		return new MatchSchedule(Path.Combine(path, "match-reminders.json"));
	}

	public PanelWindow(Screen screen, bool fullscreen, DesktopPreferences preferences)
	{
		this.preferences = preferences;
		matchSchedule = preferences.matches ? CreateMatchSchedule() : null;
		isFullscreen = fullscreen;
		Text = "余量观测台";
		base.StartPosition = FormStartPosition.Manual;
		base.AutoScaleMode = AutoScaleMode.None;
		if (fullscreen)
		{
			base.FormBorderStyle = FormBorderStyle.None;
			base.Bounds = screen.Bounds;
		}
		else
		{
			Rectangle workingArea = screen.WorkingArea;
			Size size = LoadSavedWindowSize();
			int num = Math.Min(size.Width, Math.Max(640, workingArea.Width - 40));
			int num2 = Math.Min(size.Height, Math.Max(480, workingArea.Height - 40));
			base.Bounds = new Rectangle(workingArea.X + (workingArea.Width - num) / 2, workingArea.Y + (workingArea.Height - num2) / 2, num, num2);
			base.ResizeEnd += delegate
			{
				SaveWindowSize();
			};
			base.FormClosing += delegate
			{
				SaveWindowSize();
			};
		}
		base.FormClosing += delegate(object sender, FormClosingEventArgs args)
		{
			if (!exiting && args.CloseReason == CloseReason.UserClosing)
			{
				args.Cancel = true;
				HideToTray();
			}
		};
		base.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
		CreateTray();
		BackColor = Color.FromArgb(12, 16, 21);
		AddBrowser();
		timer.Interval = 300000;
		timer.Tick += async delegate
		{
			await Task.WhenAll(UpdateQuota(), ReadResetForecast());
		};
		agentTimer.Interval = 1000;
		agentTimer.Tick += async delegate
		{
			if (preferences.matches) ShowMatchReminders();
			ReadAgentActivity();
			RefreshFloatingQuota();
			await CheckClaudeCache();
		};
		matchRefreshTimer.Interval = 900000;
		matchRefreshTimer.Tick += async delegate
		{
			await matchSchedule.Refresh(PublishMatchSchedule);
		};
		liveMatchTimer.Interval = 30000;
		liveMatchTimer.Tick += async delegate
		{
			if (matchRefreshTimer.Interval > liveMatchTimer.Interval)
			{
				await matchSchedule.Refresh(PublishMatchSchedule, true);
			}
		};
		updateTimer.Interval = 3600000;
		updateTimer.Tick += async delegate
		{
			await FindUpdate();
		};
		lanTimer.Interval = 10000;
		lanTimer.Tick += async delegate
		{
			await CheckLan();
		};
		sessionDelay.Interval = 100;
		sessionDelay.Tick += async delegate
		{
			sessionDelay.Stop();
			await ReadSessions();
		};
		accountDelay.Interval = 250;
		accountDelay.Tick += async delegate
		{
			accountDelay.Stop();
			await UpdateQuota();
		};
		networkTimer.Interval = 600000;
		networkTimer.Tick += async delegate
		{
			await CheckNetwork();
		};
		claudeTimer.Interval = 300000;
		claudeTimer.Tick += async delegate
		{
			await ReadClaudeQuota();
		};
		claudeDelay.Tick += async delegate
		{
			claudeDelay.Stop();
			await ReadClaudeQuota();
		};
		antigravityDelay.Interval = 100;
		antigravityDelay.Tick += async delegate
		{
			antigravityDelay.Stop();
			await ReadAntigravityQuota();
		};
		antigravityTimer.Interval = 300000;
		antigravityTimer.Tick += async delegate
		{
			await ReadAntigravityQuota();
		};
		grokDelay.Interval = 100;
		grokDelay.Tick += async delegate
		{
			grokDelay.Stop();
			await ReadGrokQuota();
		};
		grokTimer.Interval = 300000;
		grokTimer.Tick += async delegate
		{
			await ReadGrokQuota();
		};
		deviceBatteryTimer.Interval = 30000;
		deviceBatteryTimer.Tick += async delegate
		{
			await ReadDeviceBatteries();
		};
		base.VisibleChanged += async delegate
		{
			await SetDeviceBatteryPolling();
		};
		base.VisibleChanged += delegate
		{
			UpdateMatchRefreshInterval();
		};
		base.Resize += delegate
		{
			UpdateMatchRefreshInterval();
		};
		Func<Task> startBrowser = null;
		startBrowser = async delegate
		{
			try
			{
				string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuotaPanel", "WebView");
				CoreWebView2Environment env = (networkEnvironment = await CoreWebView2Environment.CreateAsync(null, profile));
				await browser.EnsureCoreWebView2Async(env);
				CoreWebView2 core = browser.CoreWebView2;
				core.ProcessFailed += async delegate(object sender, CoreWebView2ProcessFailedEventArgs args)
				{
					if (args.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
					{
						core.Reload();
						return;
					}
					if (args.ProcessFailedKind != CoreWebView2ProcessFailedKind.BrowserProcessExited) return;
					await Task.Delay(1000);
					if (base.IsDisposed || base.Disposing) return;
					ReplaceBrowser();
					await startBrowser();
				};
				core.Settings.AreDefaultContextMenusEnabled = false;
				core.Settings.IsZoomControlEnabled = false;
				string uiDir = Path.Combine(Application.StartupPath, "界面");
				long uiVer = 0L;
				string[] array = new string[] { "index.html", "language.js", "panel.css", "panel.js", "quota-display.js", "match-schedule.css", "match-schedule.js", "device-battery.css", "device-battery.js" };
				foreach (string path in array)
				{
					string path2 = Path.Combine(uiDir, path);
					if (File.Exists(path2))
					{
						uiVer = Math.Max(uiVer, File.GetLastWriteTimeUtc(path2).Ticks);
					}
				}
				core.SetVirtualHostNameToFolderMapping("quota-panel.local", uiDir, CoreWebView2HostResourceAccessKind.DenyCors);
				try
				{
					await core.CallDevToolsProtocolMethodAsync("Network.clearBrowserCache", "{}");
				}
				catch
				{
				}
				core.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs args)
				{
					args.Cancel = !args.Uri.StartsWith("https://quota-panel.local/index.html", StringComparison.Ordinal);
				};
				if (preferences.lan && preview == null && !checkingLan)
					preview = LanPreview.TryStart(preferences.matches ? (Action)RequestTabletMatchRefresh : null, preferences);
				if (preferences.lan) lanTimer.Start();
				string optionsScript = File.ReadAllText(Path.Combine(uiDir, "desktop-options.js"), Encoding.UTF8);
				await core.AddScriptToExecuteOnDocumentCreatedAsync(preferences.Script(preview) + optionsScript);
				if (preferences.matches)
					await core.AddScriptToExecuteOnDocumentCreatedAsync(File.ReadAllText(Path.Combine(uiDir, "match-follows.js"), Encoding.UTF8));
				string deviceScript = Path.Combine(uiDir, "device-battery.js");
				if (File.Exists(deviceScript))
				{
					await core.AddScriptToExecuteOnDocumentCreatedAsync(File.ReadAllText(deviceScript, Encoding.UTF8));
				}
				core.WebMessageReceived += async delegate(object sender, CoreWebView2WebMessageReceivedEventArgs args)
				{
					if (!args.Source.StartsWith("https://quota-panel.local/index.html", StringComparison.Ordinal)) return;
					string command = args.TryGetWebMessageAsString();
					if (preferences.matches && command == "matchFollows")
					{
						core.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(matchSchedule.FollowData()));
						return;
					}
					if (preferences.matches && command.StartsWith("matchFollows:", StringComparison.Ordinal))
					{
						try
						{
							matchSchedule = matchSchedule.SaveFollows(command.Substring("matchFollows:".Length));
						}
						catch (Exception)
						{
							core.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new { type = "matchFollowsSaved", ok = false }));
							return;
						}
						matchNotices.Clear();
						if (matchNotice != null) matchNotice.Dismiss();
						core.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new { type = "matchFollowsSaved", ok = true }));
						PublishMatchSchedule();
						await matchSchedule.Refresh(PublishMatchSchedule);
						return;
					}
					if (command.StartsWith("preferences:", StringComparison.Ordinal))
					{
						if (updating) return;
						try
						{
							if (preferences.Save(command.Substring("preferences:".Length), this)) PortableUpdate.Restart();
						}
						catch (Exception)
						{
							MessageBox.Show(this, Program.Tr("无法保存设置或重启，请检查本机目录权限。", "Could not save settings or restart. Check folder permissions."), Text);
						}
						return;
					}
					switch (command)
					{
					case "language:en":
					case "language:zh":
						Program.English = command == "language:en";
						Text = Program.Tr(Program.Title, Program.EnglishTitle);
						tray.Text = Text + " v" + PortableUpdate.Current;
						break;
					case "checkUpdate":
						if (updating) break;
						updating = true;
						try { await PortableUpdate.Check(this, SendUpdateStatus); }
						finally { updating = false; }
						break;
					case "matchScheduleOpen":
					case "matchScheduleClose":
						if (!preferences.matches) break;
						matchPageOpen = command == "matchScheduleOpen";
						UpdateMatchRefreshInterval();
						if (matchPageOpen)
						{
							PublishMatchSchedule();
							await matchSchedule.Refresh(PublishMatchSchedule);
						}
						break;
					case "matchThemeLight":
					case "matchThemeClassic":
						matchLight = command == "matchThemeLight";
						break;
					case "deviceBatteryOpen":
					case "deviceBatteryClose":
						deviceBatteryOpen = command == "deviceBatteryOpen";
						await SetDeviceBatteryPolling();
						break;
					default:
						if (command.StartsWith("phoneAlias:", StringComparison.Ordinal))
						{
							var parts = command.Split(new char[] { ':' }, 3);
							if (parts.Length == 3)
							{
								var view = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(parts[2]);
								object name, owner;
								string agent = view.TryGetValue("agent", out name) ? name as string : "codex";
								var card = agent == "codex" ? mobileQuota : agent == "claude" ? claudeQuota :
									agent == "antigravity" ? antigravityQuota : agent == "grok" ? grokQuota : null;
								if (card != null && card.TryGetValue("accountKey", out owner) && object.Equals(owner, parts[1]))
								{
									view["owner"] = owner;
									mobileViews[agent] = view;
									UpdateMobileData();
								}
							}
						}
						else if (command.StartsWith("agentOrder:", StringComparison.Ordinal))
						{
							SetMobileAgentOrder(command.Substring("agentOrder:".Length));
						}
						else if (command == "close")
						{
							Close();
						}
						else if (command.StartsWith("showOrb:", StringComparison.Ordinal))
						{
							ShowFloatingQuota(command.Substring("showOrb:".Length));
						}
						else if (command == "exitChanged")
						{
							await CheckNetwork();
						}
						else if (command == "ready")
						{
							WatchAccount();
							updateTimer.Start();
							ShowNewerVersion();
							timer.Start();
							if (preferences.network) networkTimer.Start();
							agentTimer.Start();
							if (preferences.matches) matchRefreshTimer.Start();
							if (preferences.matches) liveMatchTimer.Start();
							ReadAgentActivity();
							UpdateMobileData();
							if (preferences.matches) PublishMatchSchedule();
							claudeTimer.Start();
							antigravityTimer.Start();
							grokTimer.Start();
							await Task.WhenAll(FindUpdate(), UpdateQuota(), CheckNetwork(), ReadClaudeQuota(), ReadAntigravityQuota(), ReadGrokQuota(), ReadResetForecast(), preferences.matches ? matchSchedule.Refresh(PublishMatchSchedule) : Task.FromResult(false));
						}
						break;
					}
				};
				core.Navigate("https://quota-panel.local/index.html?v=" + uiVer);
			}
			catch (Exception ex)
			{
				if (base.IsDisposed || base.Disposing) return;
				MessageBox.Show(Program.Tr("看板启动失败：", "Dashboard failed to start: ") + ex.Message, Text);
				ExitProgram();
			}
		};
		base.Shown += async delegate
		{
			await startBrowser();
		};
		base.FormClosed += delegate
		{
			if (accountWatcher != null)
			{
				accountWatcher.Dispose();
			}
			if (sessionWatcher != null)
			{
				sessionWatcher.Dispose();
			}
			sessionDelay.Dispose();
			accountDelay.Dispose();
			timer.Dispose();
			networkTimer.Dispose();
			claudeTimer.Dispose();
			claudeDelay.Dispose();
			if (claudeProfile != null)
			{
				claudeProfile.Dispose();
			}
			if (claudeUsageHistory != null)
			{
				claudeUsageHistory.Dispose();
			}
			if (claudeCache != null)
			{
				claudeCache.Dispose();
			}
			antigravityTimer.Dispose();
			antigravityDelay.Dispose();
			if (antigravitySessions != null)
			{
				antigravitySessions.Dispose();
			}
			if (antigravityHub != null)
			{
				antigravityHub.Dispose();
			}
			grokTimer.Dispose();
			grokDelay.Dispose();
			if (grokPersistence != null)
			{
				grokPersistence.Dispose();
			}
			if (grokLogin != null) grokLogin.Dispose();
			lanTimer.Dispose();
			updateTimer.Dispose();
			if (preview != null)
			{
				preview.Dispose();
			}
		};
		base.FormClosed += delegate
		{
			deviceBatteryOpen = false;
			deviceBatteryTimer.Dispose();
			agentTimer.Dispose();
			if (claudeSessions != null)
			{
				claudeSessions.Dispose();
			}
			if (floatingQuota != null)
			{
				floatingQuota.Dispose();
			}
		};
		base.FormClosed += delegate
		{
			matchRefreshTimer.Dispose();
			liveMatchTimer.Dispose();
			if (matchNotice != null)
			{
				matchNotice.Dispose();
			}
			tray.ContextMenuStrip.Dispose();
			tray.Dispose();
			browser.Dispose();
			Application.ExitThread();
		};
	}

	private void AddBrowser()
	{
		browser.DefaultBackgroundColor = BackColor;
		browser.Dock = DockStyle.Fill;
		base.Controls.Add(browser);
	}

	// The control cannot be reused after its browser process dies.
	private void ReplaceBrowser()
	{
		base.Controls.Remove(browser);
		browser.Dispose();
		browser = new WebView2();
		claudeJson = null;
		matchPageOpen = false;
		deviceBatteryOpen = false;
		AddBrowser();
	}

	private void PostToPanel(string json)
	{
		try
		{
			if (browser.CoreWebView2 != null) browser.CoreWebView2.PostWebMessageAsJson(json);
		}
		catch (InvalidOperationException) { }
		catch (COMException) { }
	}

	// Looks for a published version once a day, retrying hourly after a failure. Never downloads.
	private async Task FindUpdate()
	{
		if (updating || (DateTime.UtcNow - lastUpdateCheck).TotalHours < 23.5) return;
		DateTime previous = lastUpdateCheck;
		lastUpdateCheck = DateTime.UtcNow;
		try
		{
			newerVersion = await PortableUpdate.NewerVersion();
		}
		catch (Exception)
		{
			lastUpdateCheck = previous;
			return;
		}
		ShowNewerVersion();
	}

	private void ShowNewerVersion()
	{
		if (newerVersion != null && !base.IsDisposed && !base.Disposing)
			PostToPanel(new JavaScriptSerializer().Serialize(new { type = "updateAvailable", version = newerVersion }));
	}

	private void SendUpdateStatus(string text, bool busy)
	{
		if (!IsDisposed && !Disposing && browser.CoreWebView2 != null)
			PostToPanel(new JavaScriptSerializer().Serialize(new { type = "updateStatus", text, busy }));
	}

	private void PublishMatchSchedule()
	{
		if (!base.IsDisposed && !base.Disposing)
		{
			string text = new JavaScriptSerializer().Serialize(matchSchedule.Display(DateTimeOffset.UtcNow));
			if (preview != null)
			{
				preview.MatchData = Encoding.UTF8.GetBytes(text);
			}
			PostToPanel(text);
		}
	}

	// Restarts the phone dashboard after the network drops, comes up late or changes address.
	private async Task CheckLan()
	{
		if (checkingLan) return;
		checkingLan = true;
		try
		{
			LanPreview current = preview;
			if (current != null)
			{
				if (await Task.Run(() => current.Reachable())) return;
				current.Dispose();
				if (base.IsDisposed || base.Disposing) return;
				preview = null;
			}
			LanPreview next = await Task.Run(() => LanPreview.TryStart(preferences.matches ? (Action)RequestTabletMatchRefresh : null, preferences));
			if (base.IsDisposed || base.Disposing)
			{
				if (next != null) next.Dispose();
				return;
			}
			preview = next;
			if (current == null && next == null) return;
			PostToPanel(new JavaScriptSerializer().Serialize(new { type = "lanUrl", url = next == null ? null : next.Url }));
			if (next == null) return;
			UpdateMobileData();
			if (preferences.matches) PublishMatchSchedule();
		}
		finally
		{
			checkingLan = false;
		}
	}

	private void RequestTabletMatchRefresh()
	{
		if (base.IsDisposed || base.Disposing || !base.IsHandleCreated)
		{
			return;
		}
		try
		{
			BeginInvoke((Action)async delegate
			{
				if (!base.IsDisposed && !base.Disposing && !((DateTime.UtcNow - tabletMatchRefreshAt).TotalSeconds < 30.0))
				{
					tabletMatchRefreshAt = DateTime.UtcNow;
					await matchSchedule.Refresh(PublishMatchSchedule);
				}
			});
		}
		catch (ObjectDisposedException)
		{
		}
		catch (InvalidOperationException)
		{
		}
	}

	private void UpdateMatchRefreshInterval()
	{
		if (!base.IsDisposed && !base.Disposing)
		{
			int num = ((matchPageOpen && base.Visible && base.WindowState != FormWindowState.Minimized) ? 30000 : 900000);
			if (matchRefreshTimer.Interval != num)
			{
				matchRefreshTimer.Interval = num;
			}
		}
	}

	private void ShowMatchReminders()
	{
		bool flag = base.Visible && base.WindowState != FormWindowState.Minimized;
		if (!flag && matchNotice != null && matchNotice.Visible)
		{
			matchNotice.Dismiss();
		}
		foreach (Tuple<ScheduledMatch, bool> item2 in matchSchedule.Due(DateTimeOffset.UtcNow))
		{
			matchNotices.Enqueue(item2);
			if (item2.Item2)
			{
				PublishMatchSchedule();
			}
		}
		if ((matchNotices.Count == 0 && matchSchedule.ScoreChanges.Count == 0) || (matchNotice != null && matchNotice.Visible) || (lastWindowsMatchNotice.IsRunning && lastWindowsMatchNotice.ElapsedMilliseconds < MatchNotice.DisplayMilliseconds))
		{
			return;
		}
		lastWindowsMatchNotice.Restart();
		if (matchSchedule.ScoreChanges.Count > 0)
		{
			var change = matchSchedule.ScoreChanges.Dequeue();
			tray.ShowBalloonTip(MatchNotice.DisplayMilliseconds, change.Title, change.Body, ToolTipIcon.Info);
			return;
		}
		Tuple<ScheduledMatch, bool> tuple = matchNotices.Dequeue();
		ScheduledMatch item = tuple.Item1;
		tray.ShowBalloonTip(MatchNotice.DisplayMilliseconds, MatchNotice.Heading(item, tuple.Item2), MatchNotice.Teams(item, "vs"), ToolTipIcon.Info);
		if (flag)
		{
			if (matchNotice == null)
			{
				matchNotice = new MatchNotice(this);
			}
			matchNotice.Present(item, tuple.Item2, matchLight);
		}
	}

	private async Task SetDeviceBatteryPolling()
	{
		if (!base.IsDisposed && !base.Disposing)
		{
			if (!deviceBatteryOpen || !base.Visible)
			{
				deviceBatteryTimer.Stop();
				return;
			}
			deviceBatteryTimer.Start();
			await ReadDeviceBatteries();
		}
	}

	private async Task ReadDeviceBatteries()
	{
		if (readingDeviceBattery || !deviceBatteryOpen || !base.Visible)
		{
			return;
		}
		readingDeviceBattery = true;
		try
		{
			List<DeviceBatteryRow> devices = null;
			try
			{
				devices = await DeviceBattery.Read();
			}
			catch (Exception)
			{
			}
			if (!base.IsDisposed && !base.Disposing && deviceBatteryOpen && base.Visible && browser.CoreWebView2 != null)
			{
				string payload = new JavaScriptSerializer().Serialize(new
				{
					devices = devices,
					failed = (devices == null)
				});
				await browser.CoreWebView2.ExecuteScriptAsync("window.showDeviceBatteries(" + payload + ")");
			}
		}
		catch (InvalidOperationException)
		{
			if (!base.IsDisposed && !base.Disposing)
			{
				throw;
			}
		}
		finally
		{
			readingDeviceBattery = false;
		}
	}

	private void ShowFloatingQuota(string preferredAgent)
	{
		switch (preferredAgent)
		{
		case "codex":
		case "claude":
		case "antigravity":
		case "grok":
			orbPreferredAgent = preferredAgent;
			break;
		}
		if (floatingQuota == null)
		{
			string positionFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuotaPanel", "orb-position.txt");
			floatingQuota = new FloatingQuotaWindow(Screen.FromControl(this), positionFile, RestorePanel);
			floatingQuota.FormClosing += delegate(object sender, FormClosingEventArgs args)
			{
				if (args.CloseReason == CloseReason.UserClosing || args.CloseReason == CloseReason.TaskManagerClosing)
				{
					args.Cancel = true;
					BeginInvoke(args.CloseReason == CloseReason.UserClosing ? new Action(HideToTray) : new Action(ExitProgram));
				}
			};
		}
		UpdateFloatingQuota();
		floatingQuota.Show();
		Hide();
	}

	private void CreateTray()
	{
		ContextMenuStrip menu = new ContextMenuStrip();
		ToolStripItem open = menu.Items.Add("", null, delegate { BringPanelToFront(); });
		ToolStripItem exit = menu.Items.Add("", null, delegate { ExitProgram(); });
		Action translate = delegate
		{
			open.Text = Program.Tr("打开看板", "Open dashboard");
			exit.Text = Program.Tr("退出", "Exit");
		};
		translate();
		menu.Opening += delegate { translate(); };
		tray = new NotifyIcon
		{
			Icon = base.Icon,
			Text = this.Text + " v" + PortableUpdate.Current,
			ContextMenuStrip = menu,
			Visible = true
		};
		tray.MouseClick += delegate(object sender, MouseEventArgs args)
		{
			if (args.Button == MouseButtons.Left) BringPanelToFront();
		};
	}

	private void HideToTray()
	{
		if (floatingQuota != null) floatingQuota.Hide();
		Hide();
	}

	private void ExitProgram()
	{
		exiting = true;
		Close();
	}

	private void RestorePanel()
	{
		Show();
		Activate();
		floatingQuota.Hide();
	}

	protected override void WndProc(ref Message m)
	{
		if (Program.ActivateMessage != 0 && m.Msg == Program.ActivateMessage)
		{
			BringPanelToFront();
		}
		else if (Program.ExitMessage != 0 && m.Msg == Program.ExitMessage)
		{
			BeginInvoke(new Action(ExitProgram));
		}
		else
		{
			base.WndProc(ref m);
		}
	}

	private void BringPanelToFront()
	{
		if (floatingQuota != null && floatingQuota.Visible)
		{
			RestorePanel();
		}
		else if (!base.Visible)
		{
			Show();
		}
		if (base.WindowState == FormWindowState.Minimized)
		{
			base.WindowState = FormWindowState.Normal;
		}
		bool flag = false;
		Screen[] allScreens = Screen.AllScreens;
		foreach (Screen screen in allScreens)
		{
			Rectangle rectangle = Rectangle.Intersect(base.Bounds, screen.WorkingArea);
			if (rectangle.Width >= 80 && rectangle.Height >= 80)
			{
				flag = true;
				break;
			}
		}
		if (!flag)
		{
			Rectangle workingArea = Screen.PrimaryScreen.WorkingArea;
			int num = Math.Min(Math.Max(base.Width, 800), workingArea.Width);
			int num2 = Math.Min(Math.Max(base.Height, 600), workingArea.Height);
			base.Bounds = new Rectangle(workingArea.X + (workingArea.Width - num) / 2, workingArea.Y + (workingArea.Height - num2) / 2, num, num2);
		}
		bool topMost = base.TopMost;
		base.TopMost = true;
		base.TopMost = topMost;
		BringToFront();
		Activate();
	}

	private void RefreshFloatingQuota()
	{
		if (floatingQuota != null && floatingQuota.Visible)
		{
			UpdateFloatingQuota();
		}
	}

	private void UpdateFloatingQuota()
	{
		string text = lastAgent ?? orbPreferredAgent;
		object obj;
		switch (text)
		{
		default:
			obj = null;
			break;
		case "codex":
			obj = mobileQuota;
			break;
		case "grok":
			obj = grokQuota;
			break;
		case "antigravity":
			obj = antigravityQuota;
			break;
		case "claude":
			obj = claudeQuota;
			break;
		}
		Dictionary<string, object> data = (Dictionary<string, object>)obj;
		floatingQuota.SetQuota(text, data);
	}

	private void ReadAgentActivity()
	{
		IntPtr foregroundWindow = GetForegroundWindow();
		int processId;
		if (foregroundWindow == IntPtr.Zero || GetWindowThreadProcessId(foregroundWindow, out processId) == 0)
		{
			return;
		}
		string text = null;
		try
		{
			using (Process process = Process.GetProcessById(processId))
			{
				switch (process.ProcessName.ToLowerInvariant())
				{
				case "chatgpt":
					if (process.MainModule.FileName.IndexOf("\\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						text = "codex";
					}
					break;
				case "codex":
					text = "codex";
					break;
				case "claude":
				case "claude-code":
					text = "claude";
					break;
				case "antigravity":
					text = "antigravity";
					break;
				case "grok bot":
				case "grokbot":
					text = "grok";
					break;
				case "windowsterminal":
				case "conhost":
				{
					StringBuilder stringBuilder = new StringBuilder(256);
					GetWindowText(foregroundWindow, stringBuilder, stringBuilder.Capacity);
					string text2 = stringBuilder.ToString();
					if (text2.IndexOf("Claude Code", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						text = "claude";
					}
					else if (text2.Equals("Codex", StringComparison.OrdinalIgnoreCase) || text2.StartsWith("Codex ", StringComparison.OrdinalIgnoreCase))
					{
						text = "codex";
					}
					break;
				}
				}
			}
		}
		catch (ArgumentException)
		{
			return;
		}
		catch (InvalidOperationException)
		{
			return;
		}
		catch (Win32Exception)
		{
			return;
		}
		if (text != null && !(text == lastAgent))
		{
			lastAgent = text;
			PostToPanel(new JavaScriptSerializer().Serialize(new
			{
				type = "agentActivity",
				agent = text
			}));
			if (text == "claude" && claudeQuota != null && !object.Equals(claudeQuota["state"], "ready"))
			{
				QueueClaude(false);
			}
			if (text == "grok" && grokQuota != null && !object.Equals(grokQuota["state"], "ready"))
			{
				QueueGrok();
			}
		}
	}

	private FileSystemWatcher WatchClaude(string folder, string pattern, bool profile, bool recursive = false)
	{
		if (!Directory.Exists(folder))
		{
			return null;
		}
		FileSystemWatcher fileSystemWatcher = new FileSystemWatcher(folder, pattern);
		try
		{
			fileSystemWatcher.IncludeSubdirectories = recursive;
			fileSystemWatcher.SynchronizingObject = this;
			fileSystemWatcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite;
			FileSystemEventHandler value = delegate
			{
				QueueClaude(profile);
			};
			fileSystemWatcher.Changed += value;
			fileSystemWatcher.Created += value;
			fileSystemWatcher.Deleted += value;
			fileSystemWatcher.Renamed += delegate
			{
				QueueClaude(profile);
			};
			fileSystemWatcher.Error += delegate
			{
				QueueClaude(profile);
			};
			fileSystemWatcher.EnableRaisingEvents = true;
			return fileSystemWatcher;
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		fileSystemWatcher.Dispose();
		return null;
	}

	private void QueueClaude(bool profile)
	{
		if (base.IsDisposed || base.Disposing)
		{
			return;
		}
		if (profile)
		{
			string text = claudeReader.Account();
			if (text != claudeAccount)
			{
				claudeAccount = text;
				claudeRevision++;
				PublishClaude(ClaudeDesktopQuota.State("syncing"));
			}
		}
		claudePending = true;
		if (!claudeDelay.Enabled || profile)
		{
			claudeDelay.Stop();
			claudeDelay.Interval = (profile ? 250 : ((int)Math.Max(100.0, 2000.0 - (DateTime.UtcNow - claudeLastRead).TotalMilliseconds)));
			claudeDelay.Start();
		}
	}

	private void PublishClaude(Dictionary<string, object> data)
	{
		string scope = string.IsNullOrEmpty(claudeAccount) ? null : CodexQuota.AccountKey(claudeAccount);
		ClaudeDesktopQuota.EstimateResets(data, claudeHistory.LastReading(scope));
		data = claudeHistory.Card("claude", data, scope);
		string text = new JavaScriptSerializer().Serialize(data);
		if (!(claudeJson == text))
		{
			claudeQuota = data;
			claudeJson = text;
			RefreshFloatingQuota();
			PostToPanel(text);
			UpdateMobileData();
		}
	}

	private async Task CheckClaudeCache()
	{
		if (base.IsDisposed || base.Disposing || readingClaude || checkingClaudeCache || claudeDelay.Enabled || claudeQuota == null || (DateTime.UtcNow - claudeLastCheck).TotalSeconds < 2.0)
		{
			return;
		}
		object state = claudeQuota["state"];
		if (object.Equals(state, "waiting") || (!claudeQuota.ContainsKey("at") && !object.Equals(state, "openUsage")) || (object.Equals(state, "openUsage") && (DateTime.UtcNow - claudeLastRead).TotalSeconds < 5.0))
		{
			return;
		}
		checkingClaudeCache = true;
		claudeLastCheck = DateTime.UtcNow;
		try
		{
			if (await Task.Run(() => claudeReader.CacheChanged()))
			{
				QueueClaude(false);
			}
		}
		finally
		{
			checkingClaudeCache = false;
		}
	}

	private async Task ReadClaudeQuota()
	{
		if (base.IsDisposed || base.Disposing)
		{
			return;
		}
		if (readingClaude)
		{
			claudePending = true;
			return;
		}
		readingClaude = true;
		claudePending = false;
		claudeLastRead = DateTime.UtcNow;
		try
		{
			if (claudeProfile == null)
			{
				claudeAccount = claudeReader.Account();
				claudeProfile = WatchClaude(ClaudeDesktopQuota.Folder(), "config.json", true);
			}
			if (claudeUsageHistory == null)
			{
				claudeUsageHistory = WatchClaude(ClaudeDesktopQuota.Folder(), ClaudeDesktopQuota.HistoryName, false);
			}
			string cacheFolder = ClaudeDesktopQuota.CacheFolder();
			string cacheFilter = ClaudeDesktopQuota.CacheFilter(cacheFolder);
			if (claudeCache == null)
			{
				claudeCache = WatchClaude(cacheFolder, cacheFilter, false);
			}
			else if (claudeCache.Filter != cacheFilter)
			{
				claudeCache.Filter = cacheFilter;
			}
			if (claudeSessions == null)
			{
				claudeSessions = WatchClaude(Path.Combine(ClaudeDesktopQuota.Folder(), "claude-code-sessions"), "local_*.json", false, true);
			}
			int revision = claudeRevision;
			Dictionary<string, object> data = await Task.Run(() => claudeReader.Read(revision));
			if (base.IsDisposed || base.Disposing || revision != claudeRevision)
			{
				return;
			}
			object previousAt;
			object nextAt;
			if (claudeReader.Account() != claudeAccount)
			{
				QueueClaude(true);
			}
			else if (object.Equals(data["state"], "waiting") || claudeQuota == null || !claudeQuota.TryGetValue("at", out previousAt) || !data.TryGetValue("at", out nextAt) || string.CompareOrdinal((string)nextAt, (string)previousAt) >= 0)
			{
				if (!object.Equals(data["state"], "waiting") && claudeQuota != null && WeeklyQuotaIncreased(claudeQuota, data))
				{
					QueueClaude(false);
				}
				PublishClaude(data);
				claudeTimer.Stop();
				claudeTimer.Start();
			}
		}
		finally
		{
			readingClaude = false;
			if (claudePending && !claudeDelay.Enabled)
			{
				QueueClaude(false);
			}
		}
	}

	private FileSystemWatcher WatchAntigravity(string folder, string pattern, bool hub)
	{
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini", "antigravity", folder);
		if (!Directory.Exists(path))
		{
			return null;
		}
		FileSystemWatcher fileSystemWatcher = new FileSystemWatcher(path, pattern);
		try
		{
			fileSystemWatcher.SynchronizingObject = this;
			fileSystemWatcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite;
			FileSystemEventHandler value = delegate
			{
				QueueAntigravity(hub);
			};
			fileSystemWatcher.Created += value;
			fileSystemWatcher.Changed += value;
			fileSystemWatcher.Deleted += value;
			fileSystemWatcher.Renamed += delegate
			{
				QueueAntigravity(hub);
			};
			fileSystemWatcher.Error += delegate
			{
				QueueAntigravity(hub);
			};
			fileSystemWatcher.EnableRaisingEvents = true;
			return fileSystemWatcher;
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		fileSystemWatcher.Dispose();
		return null;
	}

	private void QueueAntigravity(bool hubChanged)
	{
		if (!base.IsDisposed && !base.Disposing)
		{
			if (hubChanged)
			{
				antigravityRevision++;
				PublishAntigravity(new Dictionary<string, object>
				{
					{ "type", "antigravity" },
					{ "state", "syncing" }
				});
			}
			antigravityPending = true;
			if (!antigravityDelay.Enabled || hubChanged)
			{
				double val = 5000.0 - (DateTime.UtcNow - antigravityLastRequest).TotalMilliseconds;
				antigravityDelay.Interval = (hubChanged ? 250 : ((int)Math.Max(100.0, Math.Min(5000.0, val))));
				antigravityDelay.Stop();
				antigravityDelay.Start();
			}
		}
	}

	private void PublishAntigravity(Dictionary<string, object> data)
	{
		object scope;
		data.TryGetValue("cacheScope", out scope);
		data = antigravityHistory.Card("antigravity", data, scope as string);
		antigravityQuota = data;
		RefreshFloatingQuota();
		PostToPanel(new JavaScriptSerializer().Serialize(data));
		UpdateMobileData();
	}

	private async Task ReadAntigravityQuota()
	{
		if (base.IsDisposed || base.Disposing)
		{
			return;
		}
		if (readingAntigravity)
		{
			antigravityPending = true;
			return;
		}
		readingAntigravity = true;
		antigravityPending = false;
		int revision = antigravityRevision;
		antigravityLastRequest = DateTime.UtcNow;
		try
		{
			if (antigravitySessions == null)
			{
				antigravitySessions = WatchAntigravity("conversations", "*.db*", false);
			}
			if (antigravityHub == null)
			{
				antigravityHub = WatchAntigravity("daemon", "hub_*.json", true);
			}
			Dictionary<string, object> data = await Task.Run(() => AntigravityQuota.Read());
			if (!base.IsDisposed && !base.Disposing && revision == antigravityRevision)
			{
				PublishAntigravity(data);
				if (object.Equals(data["state"], "syncing"))
				{
					QueueAntigravity(false);
				}
				antigravityTimer.Stop();
				antigravityTimer.Start();
			}
		}
		finally
		{
			readingAntigravity = false;
			if (antigravityPending && !antigravityDelay.Enabled)
			{
				QueueAntigravity(false);
			}
		}
	}

	private FileSystemWatcher WatchGrok(string folder, string filter)
	{
		if (!Directory.Exists(folder))
		{
			return null;
		}
		FileSystemWatcher fileSystemWatcher = new FileSystemWatcher(folder, filter);
		try
		{
			fileSystemWatcher.SynchronizingObject = this;
			fileSystemWatcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite;
			FileSystemEventHandler value = delegate
			{
				QueueGrok();
			};
			fileSystemWatcher.Changed += value;
			fileSystemWatcher.Created += value;
			fileSystemWatcher.Deleted += value;
			fileSystemWatcher.Renamed += delegate
			{
				QueueGrok();
			};
			fileSystemWatcher.Error += delegate
			{
				QueueGrok();
			};
			fileSystemWatcher.EnableRaisingEvents = true;
			return fileSystemWatcher;
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		fileSystemWatcher.Dispose();
		return null;
	}

	private void QueueGrok()
	{
		if (!base.IsDisposed && !base.Disposing)
		{
			grokRevision++;
			grokPending = true;
			if (!grokDelay.Enabled)
			{
				grokDelay.Interval = 250;
				grokDelay.Stop();
				grokDelay.Start();
			}
		}
	}

	private void PublishGrok(Dictionary<string, object> data)
	{
		object scope;
		data.TryGetValue("cacheScope", out scope);
		data = grokHistory.Card("grok", data, scope as string);
		grokQuota = data;
		RefreshFloatingQuota();
		PostToPanel(new JavaScriptSerializer().Serialize(data));
		UpdateMobileData();
	}

	private async Task ReadGrokQuota()
	{
		if (base.IsDisposed || base.Disposing)
		{
			return;
		}
		if (readingGrok)
		{
			grokPending = true;
			return;
		}
		readingGrok = true;
		grokPending = false;
		int revision = grokRevision;
		try
		{
			if (grokPersistence == null)
			{
				grokPersistence = WatchGrok(GrokDesktopQuota.PersistenceFolder(), "*.blob");
			}
			if (grokLogin == null) grokLogin = WatchGrok(GrokDesktopQuota.AppDataFolder(), "desktop-status.json");
			Dictionary<string, object> data = await Task.Run(() => GrokDesktopQuota.Read());
			if (!base.IsDisposed && !base.Disposing && revision == grokRevision)
			{
				PublishGrok(data);
				grokTimer.Stop();
				grokTimer.Start();
			}
		}
		finally
		{
			readingGrok = false;
			if (grokPending && !grokDelay.Enabled)
			{
				QueueGrok();
			}
		}
	}

	private string CodexHome()
	{
		string text = Environment.GetEnvironmentVariable("CODEX_HOME");
		if (string.IsNullOrWhiteSpace(text))
		{
			text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
		}
		return text;
	}

	private string CodexAuthPath()
	{
		return Path.Combine(CodexHome(), "auth.json");
	}

	private void WatchAccount()
	{
		if (accountWatcher != null)
		{
			return;
		}
		string path = CodexHome();
		if (Directory.Exists(path))
		{
			accountWatcher = new FileSystemWatcher(path, "auth.json");
			accountWatcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite;
			accountWatcher.SynchronizingObject = this;
			accountWatcher.Created += delegate
			{
				AccountChanged();
			};
			accountWatcher.Changed += delegate
			{
				AccountChanged();
			};
			accountWatcher.Deleted += delegate
			{
				AccountChanged();
			};
			accountWatcher.Renamed += delegate
			{
				AccountChanged();
			};
			accountWatcher.Error += delegate
			{
				AccountChanged();
			};
			accountWatcher.EnableRaisingEvents = true;
		}
	}

	private void AccountChanged()
	{
		if (!base.IsDisposed && !base.Disposing)
		{
			accountRevision++;
			refreshAfterFetch = false;
			currentQuota = null;
			if (!accountDelay.Enabled)
			{
				SendQuota(new Dictionary<string, object> { { "state", "syncing" } });
			}
			accountDelay.Stop();
			accountDelay.Start();
		}
	}

	private void WatchSessions()
	{
		string text = Path.Combine(CodexHome(), "sessions");
		if (sessionWatcher == null && Directory.Exists(text))
		{
			sessionReader = new SessionQuotaReader(text);
			sessionWatcher = new FileSystemWatcher(text, "*.jsonl");
			sessionWatcher.IncludeSubdirectories = true;
			sessionWatcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite;
			sessionWatcher.SynchronizingObject = this;
			sessionWatcher.Created += SessionChanged;
			sessionWatcher.Changed += SessionChanged;
			sessionWatcher.Renamed += delegate(object s, RenamedEventArgs e)
			{
				SessionChanged(s, e);
			};
			sessionWatcher.Error += async delegate
			{
				await UpdateQuota();
			};
			sessionWatcher.EnableRaisingEvents = true;
		}
	}

	private void SessionChanged(object sender, FileSystemEventArgs e)
	{
		if (!base.IsDisposed && !base.Disposing)
		{
			changedSessions.Add(e.FullPath);
			ScheduleSessionRead();
		}
	}

	private void ScheduleSessionRead()
	{
		if (currentQuota != null && currentQuota.ContainsKey("accountKey") && !readingSessions && changedSessions.Count > 0)
		{
			sessionDelay.Start();
		}
	}

	private static bool WeeklyQuotaIncreased(Dictionary<string, object> previous, Dictionary<string, object> next)
	{
		object value;
		object value2;
		if (!previous.TryGetValue("secondary", out value) || !next.TryGetValue("secondary", out value2))
		{
			return false;
		}
		Dictionary<string, object> dictionary = value as Dictionary<string, object>;
		Dictionary<string, object> dictionary2 = value2 as Dictionary<string, object>;
		object value3;
		object value4;
		if (dictionary == null || dictionary2 == null || !dictionary.TryGetValue("usedPercent", out value3) || !dictionary2.TryGetValue("usedPercent", out value4) || value3 == null || value4 == null)
		{
			return false;
		}
		return Convert.ToDouble(value4) < Convert.ToDouble(value3);
	}

	private async Task ReadSessions()
	{
		if (readingSessions || currentQuota == null || !currentQuota.ContainsKey("accountKey"))
		{
			return;
		}
		int revision = accountRevision;
		string key = (string)currentQuota["accountKey"];
		string[] paths = new List<string>(changedSessions).ToArray();
		changedSessions.Clear();
		readingSessions = true;
		DateTime after = lastQuotaAt;
		try
		{
			Dictionary<string, object> delta = await Task.Run(() => sessionReader.ReadLatest(paths, key, after));
			if (delta == null || revision != accountRevision || base.IsDisposed || currentQuota == null || key != CodexQuota.ReadAuthAccountKey(CodexAuthPath()) || !object.Equals(key, currentQuota.ContainsKey("accountKey") ? currentQuota["accountKey"] : null))
			{
				return;
			}
			DateTime at = DateTime.Parse((string)delta["at"], null, DateTimeStyles.RoundtripKind);
			if (at <= lastQuotaAt)
			{
				return;
			}
			bool refresh = WeeklyQuotaIncreased(currentQuota, delta);
			foreach (KeyValuePair<string, object> item in delta)
			{
				currentQuota[item.Key] = item.Value;
			}
			lastQuotaAt = at;
			SendQuota(currentQuota);
			if (refresh)
			{
				if (fetchingRevision == revision)
				{
					refreshAfterFetch = true;
				}
				else
				{
					await UpdateQuota();
				}
			}
		}
		finally
		{
			readingSessions = false;
			if (!base.IsDisposed)
			{
				ScheduleSessionRead();
			}
		}
	}

	private void SendNetwork(string state, Dictionary<string, object> result)
	{
		if (!base.IsDisposed && !base.Disposing && browser.CoreWebView2 != null)
		{
			mobileNetwork = result;
			mobileNetworkState = state;
			if (state == "checking" || state == "offline")
			{
				tabletNetworkScores = null;
			}
			UpdateMobileData();
			var obj = new
			{
				type = "network",
				state = state,
				result = result,
				at = DateTime.UtcNow.ToString("o")
			};
			PostToPanel(new JavaScriptSerializer().Serialize(obj));
		}
	}

	private async Task CheckNetwork()
	{
		if (!preferences.network || checkingNetwork || base.IsDisposed)
		{
			return;
		}
		checkingNetwork = true;
		int revision = ++networkCheckRevision;
		Dictionary<string, object> result = null;
		Task<Dictionary<string, object>[]> scoreRead = null;
		try
		{
			SendNetwork("checking", null);
			scoreRead = IppureScores.Read(this, networkEnvironment);
			string script = File.ReadAllText(Path.Combine(Application.StartupPath, "界面", "net-read.js"));
			using (WebView2 probe = new WebView2
			{
				Dock = DockStyle.Fill,
				TabStop = false
			})
			{
				base.Controls.Add(probe);
				probe.SendToBack();
				await probe.EnsureCoreWebView2Async(networkEnvironment);
				if (base.IsDisposed)
				{
					return;
				}
				CoreWebView2 core = probe.CoreWebView2;
				core.Settings.IsWebMessageEnabled = false;
				core.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e)
				{
					e.Handled = true;
				};
				core.PermissionRequested += delegate(object s, CoreWebView2PermissionRequestedEventArgs e)
				{
					e.State = CoreWebView2PermissionState.Deny;
				};
				core.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs e)
				{
					e.Cancel = e.Uri != "https://ip.net.coffee/claude/";
				};
				TaskCompletionSource<bool> loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				core.NavigationCompleted += delegate(object s, CoreWebView2NavigationCompletedEventArgs e)
				{
					loaded.TrySetResult(e.IsSuccess);
				};
				core.Navigate("https://ip.net.coffee/claude/");
				if (await Task.WhenAny(loaded.Task, Task.Delay(30000)) != loaded.Task || !(await loaded.Task))
				{
					throw new IOException("Net.Coffee navigation failed");
				}
				Stopwatch elapsed = Stopwatch.StartNew();
				JavaScriptSerializer json = new JavaScriptSerializer();
				while (elapsed.ElapsedMilliseconds < 40000 && !base.IsDisposed)
				{
					Dictionary<string, object> current = json.Deserialize<Dictionary<string, object>>(await core.ExecuteScriptAsync(script));
					if (current != null)
					{
						result = current;
						Dictionary<string, object> dictionary = (Dictionary<string, object>)current["dns"];
						Dictionary<string, object> dictionary2 = (Dictionary<string, object>)current["udp"];
						if ((string)current["ip"] != "" && (string)current["geo"] != "" && (string)dictionary["state"] != "" && (string)dictionary2["state"] != "")
						{
							break;
						}
					}
					await Task.Delay(750);
				}
			}
		}
		catch (Exception)
		{
		}
		finally
		{
			checkingNetwork = false;
			SendNetwork("done", result);
		}
		if (scoreRead != null)
		{
			Dictionary<string, object>[] scores = await scoreRead;
			if (revision == networkCheckRevision && !base.IsDisposed && !base.Disposing && browser.CoreWebView2 != null)
			{
				tabletNetworkScores = IppureScores.Message(result, scores);
				UpdateMobileData();
				PostToPanel(new JavaScriptSerializer().Serialize(tabletNetworkScores));
			}
		}
	}

	private async Task ReadResetForecast()
	{
		if (!preferences.network || readingResetForecast || base.IsDisposed || base.Disposing)
		{
			return;
		}
		readingResetForecast = true;
		try
		{
			Dictionary<string, int> fresh = await ResetForecast.Read(this, networkEnvironment);
			DateTime at = DateTime.UtcNow;
			foreach (KeyValuePair<string, int> item in fresh)
			{
				resetForecasts[item.Key] = Tuple.Create(item.Value, at);
			}
			if (base.IsDisposed || base.Disposing || browser.CoreWebView2 == null)
			{
				return;
			}
			Dictionary<string, object> forecasts = new Dictionary<string, object>();
			foreach (KeyValuePair<string, Tuple<int, DateTime>> resetForecast in resetForecasts)
			{
				forecasts[resetForecast.Key] = new
				{
					probability = resetForecast.Value.Item1,
					at = resetForecast.Value.Item2.ToString("o"),
					stale = !fresh.ContainsKey(resetForecast.Key)
				};
			}
			tabletForecasts = forecasts;
			UpdateMobileData();
			var message = new
			{
				type = "resetForecast",
				forecasts = forecasts
			};
			PostToPanel(new JavaScriptSerializer().Serialize(message));
		}
		finally
		{
			readingResetForecast = false;
		}
	}

	private async Task UpdateQuota()
	{
		int revision = accountRevision;
		if (fetchingRevision == revision || accountDelay.Enabled || base.IsDisposed)
		{
			return;
		}
		fetchingRevision = revision;
		DateTime requestedAt = DateTime.UtcNow;
		try
		{
			WatchSessions();
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		string authPath = CodexAuthPath();
		string ownerBefore = CodexQuota.ReadAuthAccountKey(authPath);
		Dictionary<string, object> data;
		try
		{
			data = await Task.Run(() => CodexQuota.Read(authPath));
		}
		catch
		{
			data = new Dictionary<string, object> { { "state", "error" } };
		}
		if (revision != accountRevision || base.IsDisposed)
		{
			return;
		}
		fetchingRevision = -1;
		string ownerNow = CodexQuota.ReadAuthAccountKey(authPath);
		object reported;
		data.TryGetValue("accountKey", out reported);
		if (ownerBefore != ownerNow)
		{
			AccountChanged();
			return;
		}
		if (reported != null && ownerNow != null && !object.Equals(reported, ownerNow))
		{
			currentQuota = null;
			data = new Dictionary<string, object> { { "state", "syncing" } };
		}
		if (data.ContainsKey("ok"))
		{
			if (currentQuota != null && lastQuotaAt > requestedAt && data.ContainsKey("accountKey") && object.Equals(data["accountKey"], currentQuota["accountKey"]))
			{
				string[] array = new string[4] { "at", "primary", "secondary", "weeklyOnly" };
				foreach (string key in array)
				{
					if (currentQuota.ContainsKey(key))
					{
						data[key] = currentQuota[key];
					}
				}
				if (1 == 0)
				{
				}
			}
			else
			{
				lastQuotaAt = requestedAt;
			}
			currentQuota = data;
			ScheduleSessionRead();
		}
		else if (data.ContainsKey("state") && (string)data["state"] == "signedOut")
		{
			currentQuota = null;
		}
		else if (currentQuota != null && lastQuotaAt > requestedAt)
		{
			data = null;
		}
		if (data != null)
		{
			SendQuota(data);
		}
		timer.Stop();
		timer.Start();
		if (refreshAfterFetch)
		{
			refreshAfterFetch = false;
			await UpdateQuota();
		}
	}

	private void SendQuota(Dictionary<string, object> data)
	{
		if (base.IsDisposed || base.Disposing || browser.CoreWebView2 == null)
		{
			return;
		}
		object value;
		data.TryGetValue("accountKey", out value);
		object value2;
		data.TryGetValue("state", out value2);
		if (value == null && object.Equals(value2, "error"))
		{
			value = CodexQuota.ReadAuthAccountKey(CodexAuthPath());
			if (value != null)
			{
				data["accountKey"] = value;
			}
		}
		if (object.Equals(value2, "signedOut"))
		{
			value = null;
		}
		string owner = value as string;
		object plan;
		if (data.TryGetValue("planType", out plan) && !QuotaCache.HasReading(data))
		{
			codexHistory.UpdateKnownPlan(owner, plan as string);
		}
		mobileQuota = codexHistory.Card("codex", data, owner);
		RefreshFloatingQuota();
		UpdateMobileData();
		PostToPanel(new JavaScriptSerializer().Serialize(mobileQuota));
	}

	private void SetMobileAgentOrder(string value)
	{
		if (mobileAgentOrder == null || !(string.Join(",", mobileAgentOrder) == value))
		{
			string[] array = value.Split(',');
			if (array.Length == 4 && new HashSet<string>(array).SetEquals(new string[4] { "codex", "claude", "antigravity", "grok" }))
			{
				mobileAgentOrder = array;
				UpdateMobileData();
			}
		}
	}

	private Dictionary<string, object> MobileCard(string agent, Dictionary<string, object> source)
	{
		var card = new Dictionary<string, object>();
		if (source == null) return card;
		object value;
		foreach (string field in new[] { "primary", "secondary", "state", "at", "ok", "cached", "weeklyOnly", "planType", "resetCardCount", "resetCardExpiries" })
			if (source.TryGetValue(field, out value)) card[field] = value;
		Dictionary<string, object> view;
		if (source.TryGetValue("accountKey", out value) && mobileViews.TryGetValue(agent, out view) && object.Equals(value, view["owner"]))
		{
			if (view.TryGetValue("displayName", out value)) card["displayName"] = value;
			if (view.TryGetValue("snapshot", out value)) card["snapshot"] = value;
		}
		else
		{
			mobileViews.Remove(agent);
		}
		return card;
	}

	private void UpdateMobileData()
	{
		if (preview != null)
		{
			var data = MobileCard("codex", mobileQuota);
			data["claude"] = MobileCard("claude", claudeQuota);
			data["antigravity"] = MobileCard("antigravity", antigravityQuota);
			data["grok"] = MobileCard("grok", grokQuota);
			data["agentOrder"] = mobileAgentOrder;
			data["networkState"] = mobileNetworkState;
			if (mobileNetwork != null)
			{
				object value;
				foreach (string field in new[] { "dns", "udp", "ip", "country", "geo", "regionCode" })
					if (mobileNetwork.TryGetValue(field, out value)) data[field] = value;
			}
			data["hasExit"] = data.ContainsKey("ip") && !string.IsNullOrEmpty(Convert.ToString(data["ip"]));
			JavaScriptSerializer javaScriptSerializer = new JavaScriptSerializer();
			preview.MobileData = Encoding.UTF8.GetBytes(javaScriptSerializer.Serialize(data));
			preview.TabletData = Encoding.UTF8.GetBytes(javaScriptSerializer.Serialize(new
			{
				quota = data,
				forecasts = tabletForecasts,
				networkScores = tabletNetworkScores
			}));
		}
	}
}

internal static class CodexQuota
{
	private static bool IsWeekly(Dictionary<string, object> window)
	{
		object value;
		if (window != null && window.TryGetValue("windowDurationMins", out value))
		{
			return object.Equals(value, 10080);
		}
		return false;
	}

	internal static void SetWindows(Dictionary<string, object> data, Dictionary<string, object> primary, Dictionary<string, object> secondary, bool primaryKnown = true)
	{
		if (secondary == null && IsWeekly(primary))
		{
			secondary = primary;
			primary = null;
		}
		if (primaryKnown && primary == null && IsWeekly(secondary))
		{
			data["weeklyOnly"] = true;
			data["primary"] = null;
		}
		else if (primary != null)
		{
			data["weeklyOnly"] = false;
			data["primary"] = primary;
		}
		if (secondary != null)
		{
			data["secondary"] = secondary;
		}
	}

	public static string AccountKey(string id)
	{
		using (SHA256 sHA = SHA256.Create())
		{
			return Convert.ToBase64String(sHA.ComputeHash(Encoding.UTF8.GetBytes(id)));
		}
	}

	private static Dictionary<string, object> Response(Process p, int id, JavaScriptSerializer json)
	{
		string input;
		while ((input = p.StandardOutput.ReadLine()) != null)
		{
			Dictionary<string, object> dictionary = json.Deserialize<Dictionary<string, object>>(input);
			object value;
			if (dictionary.TryGetValue("id", out value) && Convert.ToInt32(value) == id)
			{
				if (!dictionary.TryGetValue("result", out value))
				{
					throw new InvalidDataException();
				}
				return (Dictionary<string, object>)value;
			}
		}
		throw new EndOfStreamException();
	}

	private static Dictionary<string, object> ReadAuthTokens(string path, JavaScriptSerializer json)
	{
		using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
		{
			using (StreamReader streamReader = new StreamReader(stream))
			{
				Dictionary<string, object> dictionary = json.Deserialize<Dictionary<string, object>>(streamReader.ReadToEnd());
				object value;
				return (dictionary != null && dictionary.TryGetValue("tokens", out value)) ? (value as Dictionary<string, object>) : null;
			}
		}
	}

	internal static string ReadAuthAccountKey(string path)
	{
		try
		{
			Dictionary<string, object> dictionary = ReadAuthTokens(path, new JavaScriptSerializer());
			object value;
			if (dictionary != null && dictionary.TryGetValue("account_id", out value) && !string.IsNullOrWhiteSpace(value as string))
			{
				return AccountKey((string)value);
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		catch (ArgumentException)
		{
		}
		catch (InvalidOperationException)
		{
		}
		return null;
	}

	private static string ReadAccountName(string authPath, string accountId, Dictionary<string, object> account, JavaScriptSerializer json)
	{
		object value;
		string text = ((account != null && account.TryGetValue("email", out value)) ? (value as string) : null);
		try
		{
			Dictionary<string, object> dictionary = ReadAuthTokens(authPath, json);
			object value2;
			object value3;
			if (dictionary != null && dictionary.TryGetValue("account_id", out value2) && object.Equals(value2, accountId) && dictionary.TryGetValue("id_token", out value3) && value3 is string)
			{
				string[] array = ((string)value3).Split('.');
				if (array.Length == 3)
				{
					string text2 = array[1].Replace('-', '+').Replace('_', '/');
					text2 = text2.PadRight((text2.Length + 3) / 4 * 4, '=');
					Dictionary<string, object> dictionary2 = json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Convert.FromBase64String(text2)));
					object value4;
					object value5;
					if (dictionary2 != null && dictionary2.TryGetValue("name", out value4) && !string.IsNullOrWhiteSpace(value4 as string) && (string.IsNullOrEmpty(text) || (dictionary2.TryGetValue("email", out value5) && string.Equals(value5 as string, text, StringComparison.OrdinalIgnoreCase))))
					{
						return ((string)value4).Trim();
					}
				}
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		catch (ArgumentException)
		{
		}
		catch (InvalidOperationException)
		{
		}
		catch (FormatException)
		{
		}
		int num = ((text == null) ? (-1) : text.IndexOf('@'));
		if (num <= 0)
		{
			return null;
		}
		return text.Substring(0, num);
	}

	public static Dictionary<string, object> Read(string authPath)
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs\\OpenAI\\Codex\\bin\\codex.exe");
		ProcessStartInfo processStartInfo = new ProcessStartInfo(File.Exists(text) ? text : "codex.exe", "app-server --listen stdio://");
		processStartInfo.UseShellExecute = false;
		processStartInfo.CreateNoWindow = true;
		processStartInfo.RedirectStandardInput = true;
		processStartInfo.RedirectStandardOutput = true;
		processStartInfo.RedirectStandardError = true;
		processStartInfo.StandardOutputEncoding = Encoding.UTF8;
		ProcessStartInfo startInfo = processStartInfo;
		Process p = Process.Start(startInfo);
		try
		{
			using (new System.Threading.Timer(delegate
			{
				try
				{
					p.Kill();
				}
				catch
				{
				}
			}, null, 20000, -1))
			{
				try
				{
					p.BeginErrorReadLine();
					JavaScriptSerializer json = new JavaScriptSerializer();
					p.StandardInput.WriteLine("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"quota-panel\",\"version\":\"1.0\"},\"capabilities\":{}}}");
					Response(p, 1, json);
					p.StandardInput.WriteLine("{\"method\":\"initialized\",\"params\":{}}");
					p.StandardInput.WriteLine("{\"id\":2,\"method\":\"account/read\",\"params\":{\"refreshToken\":false}}");
					Dictionary<string, object> dictionary = Response(p, 2, json);
					object value;
					if (!dictionary.TryGetValue("account", out value) || value == null)
					{
						Dictionary<string, object> dictionary2 = new Dictionary<string, object>();
						dictionary2.Add("state", "signedOut");
						return dictionary2;
					}
					p.StandardInput.WriteLine("{\"id\":3,\"method\":\"account/rateLimits/read\",\"params\":{}}");
					Dictionary<string, object> dictionary3 = Response(p, 3, json);
					object value2 = null;
					object value3;
					if (dictionary3.TryGetValue("rateLimitsByLimitId", out value3) && value3 is Dictionary<string, object>)
					{
						((Dictionary<string, object>)value3).TryGetValue("codex", out value2);
					}
					if (value2 == null)
					{
						dictionary3.TryGetValue("rateLimits", out value2);
					}
					Dictionary<string, object> dictionary4 = value2 as Dictionary<string, object>;
					if (dictionary4 == null || (dictionary4.ContainsKey("limitId") && dictionary4["limitId"] != null && Convert.ToString(dictionary4["limitId"]) != "codex"))
					{
						throw new InvalidDataException();
					}
					Dictionary<string, object> dictionary5 = new Dictionary<string, object>();
					dictionary5.Add("ok", true);
					dictionary5.Add("at", DateTime.UtcNow.ToString("o"));
					Dictionary<string, object> dictionary6 = dictionary5;
					object value4;
					if (dictionary3.TryGetValue("accountId", out value4) && !string.IsNullOrWhiteSpace(value4 as string))
					{
						dictionary6["accountKey"] = AccountKey((string)value4);
						dictionary6["accountName"] = ReadAccountName(authPath, (string)value4, value as Dictionary<string, object>, json);
					}
					object value5;
					object value6;
					if (dictionary3.TryGetValue("rateLimitResetCredits", out value5) && value5 is Dictionary<string, object> && ((Dictionary<string, object>)value5).TryGetValue("availableCount", out value6))
					{
						dictionary6["resetCardCount"] = value6;
					}
					object value7;
					dictionary4.TryGetValue("primary", out value7);
					object value8;
					dictionary4.TryGetValue("secondary", out value8);
					SetWindows(dictionary6, value7 as Dictionary<string, object>, value8 as Dictionary<string, object>);
					if (!QuotaCache.HasReading(dictionary6))
					{
						dictionary6.Remove("ok");
						dictionary6["state"] = "error";
					}
					object value9;
					var account = value as Dictionary<string, object>;
					if ((!dictionary4.TryGetValue("planType", out value9) || value9 == null || Equals(value9, "unknown")) && account != null)
					{
						account.TryGetValue("planType", out value9);
					}
					if (value9 is string)
					{
						dictionary6["planType"] = value9;
					}
					return dictionary6;
				}
				finally
				{
					p.StandardInput.Close();
					if (!p.WaitForExit(700))
					{
						p.Kill();
					}
				}
			}
		}
		finally
		{
			if (p != null)
			{
				((IDisposable)p).Dispose();
			}
		}
	}
}

static class MonitorTarget
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Device {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string description;
        public int flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string id;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string key;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string name,int index,ref Device device,int flags);
    public static Screen Find(string monitor) {
        if (String.IsNullOrWhiteSpace(monitor)) return null;
        foreach (var screen in Screen.AllScreens) {
            var device=new Device(); device.cb=Marshal.SizeOf(device);
            if (EnumDisplayDevices(screen.DeviceName,0,ref device,1) &&
                device.id.IndexOf("#"+monitor+"#",StringComparison.OrdinalIgnoreCase)>=0) return screen;
        }
        return null;
    }
}
