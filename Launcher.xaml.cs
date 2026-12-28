using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace AxiomOptimizer;

public partial class Launcher : UserControl
{
    bool _create;
    string? _picture;

    public Launcher()
    {
        InitializeComponent();
        Where.Text = Account.Online ? "" : "Accounts are saved on this PC only for now.";
        Loaded += (_, _) => Start();
    }

    public async void Start()
    {
        Visibility = Visibility.Visible;
        BeginAnimation(OpacityProperty, null);
        Form.Visibility = Visibility.Collapsed;
        Loading.Visibility = Visibility.Visible;
        Step.Text = "Checking your sign-in…";
        var signedIn = await Account.Restore();
        if (signedIn) { await Enter(); return; }
        await Task.Delay(700);
        Loading.Visibility = Visibility.Collapsed;
        Form.Visibility = Visibility.Visible;
        Form.IsEnabled = true;
        EmailBox.Focus();
    }

    async Task Enter()
    {
        Form.Visibility = Visibility.Collapsed;
        Loading.Visibility = Visibility.Visible;
        Step.Text = Account.Current is { } user ? $"Welcome, {user.Username}. Loading AXIOM…" : "Loading AXIOM…";
        (Window.GetWindow(this) as MainWindow)?.Card.Refresh();
        await Task.Delay(1200);
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(350));
        fade.Completed += (_, _) => Visibility = Visibility.Collapsed;
        BeginAnimation(OpacityProperty, fade);
        PasswordBox.Clear();
    }

    void Toggle(object sender, RoutedEventArgs e)
    {
        _create = !_create;
        NameRow.Visibility = Extra.Visibility = _create ? Visibility.Visible : Visibility.Collapsed;
        Go.Content = _create ? "Create account" : "Sign in";
        Switch.Content = _create ? "I already have an account" : "Create an account";
        Message.Text = "";
    }

    void Pick(object sender, RoutedEventArgs e)
    {
        _picture = Account.PickPicture() ?? _picture;
        if (_picture != null) Picture.Content = "Picture chosen ✓";
    }

    async void Submit(object sender, RoutedEventArgs e)
    {
        var (create, name, email, password, key) = (_create, UserBox.Text, EmailBox.Text, PasswordBox.Password, KeyBox.Text.Trim());
        if (create && key != "" && !Tester.Valid(key)) { Message.Text = "That tester key is not valid."; return; }
        Form.IsEnabled = false;
        Message.Text = "Please wait…";
        var error = await Task.Run(() => Account.SignIn(create, name, email, password));
        if (error != null) { Message.Text = error; Form.IsEnabled = true; return; }
        Message.Text = "";
        if (create && key != "") Tester.Redeem(key);
        if (create && _picture != null)
            try { Account.SetAvatar(Account.Current!.Email, _picture); }
            catch (Exception) { MessageBox.Show("That picture could not be used. You can pick another in Settings.", "AXIOM"); }
        KeyBox.Clear(); _picture = null;
        await Enter();
    }

    async void Skip(object sender, RoutedEventArgs e) => await Enter();
    void Minimize(object sender, RoutedEventArgs e) => Window.GetWindow(this).WindowState = WindowState.Minimized;
    void Quit(object sender, RoutedEventArgs e) => Window.GetWindow(this).Close();
}
