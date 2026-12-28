using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace AxiomOptimizer;

public partial class SettingsViewModel : PageViewModel, System.ComponentModel.INotifyPropertyChanged
{
    public SettingsViewModel() : base("App", "Settings", "", "", 0) { }

    static MainWindow Window => (MainWindow)Application.Current.MainWindow;

    static void Click(CheckBox box, bool value)
    {
        box.IsChecked = value;
        box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    static void Change(Action<Prefs> edit)
    {
        edit(Prefs.Now);
        Prefs.Now.Save();
        Window.ApplyPrefs();
    }

    public bool AutoStart { get => Window.AutoStart.IsChecked == true; set => Click(Window.AutoStart, value); }
    public bool Snow { get => Prefs.Now.Snow; set { Change(p => p.Snow = value); Click(Window.SnowOn, value); } }
    public bool Lights { get => Prefs.Now.Lights; set => Change(p => p.Lights = value); }
    public bool Decorations { get => Prefs.Now.Decorations; set => Change(p => p.Decorations = value); }
    public bool Countdown { get => Prefs.Now.Countdown; set => Change(p => p.Countdown = value); }
    public bool OnTop { get => Prefs.Now.OnTop; set => Change(p => p.OnTop = value); }
    public bool Fullscreen { get => Prefs.Now.Fullscreen; set => Change(p => p.Fullscreen = value); }
    public string[] Pages { get; } = ["Display", "Dashboard", "PC check", "Tweaks", "Crosshair", "FPS test"];
    public string StartPage { get => Prefs.Now.StartPage; set => Change(p => p.StartPage = value); }
    public string Who => Account.Current is { } user ? $"Signed in as {user.Username} ({user.Email})" : "Not signed in";

    public Command OpenData => new(_ =>
    {
        Directory.CreateDirectory(Prefs.Dir);
        Process.Start(new ProcessStartInfo(Prefs.Dir) { UseShellExecute = true });
    });

    public Command SignOut => new(_ => { Account.SignOut(); Window.Card.Refresh(); Window.Gate.Start(); });

    public string[] Themes { get; } = [.. AxiomOptimizer.Theme.All.Keys];
    public string Theme { get => Prefs.Now.Theme; set => Change(p => p.Theme = value); }
    public string[] Layouts { get; } = ["Left", "Right", "Below"];
    public string Layout { get => Prefs.Now.Layout; set => Change(p => p.Layout = value); }
    public int[] Scales { get; } = [90, 100, 110];
    public int UiScale { get => Prefs.Now.UiScale; set => Change(p => p.UiScale = value); }

    public string TesterKey { get; set; } = "";
    public string Message { get; private set; } = "";
    void Say(string text) { Message = text; Window.Card.Refresh(); PropertyChanged?.Invoke(this, new("")); }
    public Command Redeem => new(_ => Say(Account.Current == null ? "Sign in first." : Tester.Redeem(TesterKey) ? "Tester access is on." : "That key is not valid."));
    public Command ChangePicture => new(_ =>
    {
        if (Account.Current is not { } user) { Say("Sign in first."); return; }
        if (Account.PickPicture() is { } file) { Account.SetAvatar(user.Email, file); Say("Picture updated."); }
    });
    public Command CheckUpdates => new(async _ => Say(await Updates.Check()));
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}
