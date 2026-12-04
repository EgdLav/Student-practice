using Avalonia.Controls;
using Avalonia.Interactivity;
using Up321.Contracts;

namespace Up321.Desktop;

public sealed partial class MainWindow : Window
{
    private readonly SchoolApi _api = new();

    public MainWindow()
    {
        InitializeComponent();
        Closed += (_, _) => _api.Dispose();
        Opened += (_, _) => LoginName.Focus();
    }

    private async void SignInClick(object? sender, RoutedEventArgs e)
    {
        var login = LoginName.Text?.Trim();
        var password = LoginPassword.Text;
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password))
        {
            SetLoginMessage("Введите логин и пароль.");
            return;
        }
        await EnterAsync(() => _api.SignInAsync(login, password));
    }

    private async void StudentClick(object? sender, RoutedEventArgs e) => await EnterAsync(_api.StudentAsync);

    private async Task EnterAsync(Func<Task<UserSession>> authenticate)
    {
        LoginButton.IsEnabled = StudentButton.IsEnabled = false;
        SetLoginMessage("");
        try
        {
            var session = await authenticate();
            LoginPassword.Text = "";
            SessionRole.Text = Roles.Caption(session.Role);
            var pages = new Directories(this, _api, session.Role);
            Navigation.Children.Clear();
            Button? initial = null;
            foreach (var (section, title, open) in pages.All())
            {
                if (!Roles.Allows(session.Role, section, Operation.View)) continue;
                var button = new Button { Content = title };
                button.Click += async (_, _) => await open();
                initial ??= button;
                Navigation.Children.Add(button);
            }
            WorkScreen.IsVisible = true;
            LoginScreen.IsVisible = false;
            initial?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        catch (ApiException ex)
        {
            SetLoginMessage(ex.Message);
        }
        finally
        {
            LoginButton.IsEnabled = StudentButton.IsEnabled = true;
        }
    }

    internal void Display(Control page) => PageHost.Content = page;

    private async void LogoutClick(object? sender, RoutedEventArgs e) => await ReturnToLoginAsync();

    internal async Task ReturnToLoginAsync(string message = "")
    {
        if (!WorkScreen.IsVisible || !LogoutButton.IsEnabled) return;
        LogoutButton.IsEnabled = false;
        try
        {
            WorkScreen.IsVisible = false;
            PageHost.Content = null;
            LoginScreen.IsVisible = true;
            LoginButton.IsEnabled = StudentButton.IsEnabled = false;
            await _api.LogoutAsync();
            SetLoginMessage(message);
            LoginName.Focus();
        }
        finally
        {
            LoginButton.IsEnabled = StudentButton.IsEnabled = LogoutButton.IsEnabled = true;
        }
    }

    private void SetLoginMessage(string message)
    {
        LoginError.Text = message;
        LoginError.IsVisible = message.Length > 0;
    }
}

