using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace Up321.Desktop;

internal sealed class EditForm<T>
{
    private readonly StackPanel _fields = new() { Spacing = 12 };
    private Control? _first;

    public Func<T> Read { get; set; } = null!;

    public TextBox Field(string label, string? text, int limit, bool readOnly = false, string? placeholder = null)
    {
        var input = new TextBox { Text = text, MaxLength = limit, IsReadOnly = readOnly, Watermark = placeholder };
        AddField(label, input);
        return input;
    }

    public ComboBox Select<TChoice>(string label, IReadOnlyList<TChoice> options, TChoice? selected) where TChoice : class
    {
        var combo = new ComboBox
        {
            ItemsSource = options, SelectedItem = selected, PlaceholderText = "Выберите из списка",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AddField(label, combo);
        return combo;
    }

    private void AddField(string label, Control input)
    {
        AutomationProperties.SetName(input, label);
        _first ??= input is TextBox { IsReadOnly: true } ? null : input;
        _fields.Children.Add(new StackPanel
        {
            Spacing = 4, Children = { new TextBlock { Text = label }, input }
        });
    }

    public Task<bool> ShowAsync(Window owner, string title, Func<T, Task> submit) =>
        ShowDialogAsync(owner, title, _fields, _first, "Сохранить", () => submit(Read()));

    public static Task<bool> ConfirmAsync(Window owner, string caption, Func<Task> action) =>
        ShowDialogAsync(owner, "Удалить запись?",
            new TextBlock { Text = caption, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
            null, "Удалить", action);

    private static async Task<bool> ShowDialogAsync(Window owner, string title, Control fields, Control? first,
        string actionLabel, Func<Task> submit)
    {
        var feedback = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
        var cancel = new Button { Content = "Отмена" };
        var apply = new Button { Content = actionLabel };
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
            Children = { cancel, apply }
        };
        var body = new StackPanel
        {
            Margin = new Thickness(12), Spacing = 8,
            Children = { fields, feedback, actions }
        };
        var dialog = new Window
        {
            Title = title, Width = 450, MaxHeight = Math.Max(460, owner.Bounds.Height - 28),
            SizeToContent = SizeToContent.Height, CanResize = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = body }
        };
        ApiException? expired = null;
        var busy = false;

        dialog.Opened += (_, _) => (first ?? cancel).Focus();
        dialog.Closing += (_, e) => e.Cancel = busy;
        dialog.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && !busy)
            {
                e.Handled = true;
                dialog.Close(false);
            }
        };
        cancel.Click += (_, _) => dialog.Close(false);
        apply.Click += async (_, _) =>
        {
            apply.IsEnabled = cancel.IsEnabled = fields.IsEnabled = false;
            busy = true;
            feedback.IsVisible = false;
            try
            {
                await submit();
                busy = false;
                dialog.Close(true);
            }
            catch (ApiException ex) when (ex.SessionExpired)
            {
                expired = ex;
                busy = false;
                dialog.Close(false);
            }
            catch (Exception ex) when (ex is FormatException or ApiException)
            {
                feedback.Text = ex.Message;
                feedback.IsVisible = true;
            }
            finally
            {
                busy = false;
                apply.IsEnabled = cancel.IsEnabled = fields.IsEnabled = true;
            }
        };
        var saved = await dialog.ShowDialog<bool>(owner);
        if (expired is not null) throw expired;
        return saved;
    }

    public static int Integer(TextBox field, string error) =>
        int.TryParse(field.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value : throw new FormatException(error);

    public static decimal Money(TextBox field)
    {
        const NumberStyles style = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign;
        var text = field.Text?.Trim();
        if (decimal.TryParse(text, style, CultureInfo.CurrentCulture, out var amount) ||
            decimal.TryParse(text, style, CultureInfo.InvariantCulture, out amount))
            return amount;
        throw new FormatException("Введите зарплату числом, например 25000,50.");
    }

    public static TValue Selected<TValue>(ComboBox field, string error) =>
        field.SelectedItem is Up321.Contracts.Choice<TValue> choice ? choice.Id : throw new FormatException(error);
}

