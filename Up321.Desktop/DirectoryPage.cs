using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Up321.Contracts;

namespace Up321.Desktop;

internal sealed record Column(string Header, string Property, double Width, string? Format = null);
internal sealed record Filter<TRow>(string Label, Func<TRow, string> Value);

internal sealed class DirectoryPage<TRow, TInput, TKey> : UserControl where TRow : class
{
    private readonly MainWindow _window;
    private readonly SchoolApi _api;
    private readonly string _route;
    private readonly Func<TRow?, Task<EditForm<TInput>>> _editor;
    private readonly Func<TRow, TKey> _key;
    private readonly Func<TRow, string> _caption;
    private readonly Func<TRow, string> _searchText;
    private readonly IReadOnlyList<Filter<TRow>> _filters;
    private readonly List<ComboBox> _filterControls = [];
    private readonly List<Button> _buttons = [];
    private readonly DataGrid _grid;
    private readonly TextBox _search;
    private readonly TextBlock _message = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock _empty = new()
    {
        IsVisible = false,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };
    private readonly Button? _edit;
    private readonly Button? _delete;
    private readonly List<TRow> _rows = [];
    private readonly DataGridCollectionView _view;
    private bool _busy;

    public DirectoryPage(MainWindow window, SchoolApi api, string role, Section section, string route, string title,
        string placeholder, IReadOnlyList<Column> columns, IReadOnlyList<Filter<TRow>> filters,
        Func<TRow, string> searchText, Func<TRow, TKey> key, Func<TRow, string> caption,
        Func<TRow?, Task<EditForm<TInput>>> editor)
    {
        _window = window;
        _api = api;
        _route = route;
        _editor = editor;
        _key = key;
        _caption = caption;
        _searchText = searchText;
        _filters = filters;

        var titleBlock = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (Roles.Allows(role, section, Operation.Add))
            AddButton(actions, "Добавить", () => EditAsync(null));
        if (Roles.Allows(role, section, Operation.Edit))
            _edit = AddButton(actions, "Изменить", () => EditAsync(_grid?.SelectedItem as TRow));
        if (Roles.Allows(role, section, Operation.Delete))
            _delete = AddButton(actions, "Удалить", DeleteAsync);

        var heading = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        heading.Children.Add(titleBlock);
        Grid.SetColumn(actions, 1);
        heading.Children.Add(actions);

        _search = new TextBox { Watermark = placeholder, MaxLength = 160, MinWidth = 120 };
        AutomationProperties.SetName(_search, "Поиск");
        var toolbar = new Grid { ColumnSpacing = 8 };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
        toolbar.Children.Add(_search);
        for (var i = 0; i < filters.Count; i++)
        {
            var combo = new ComboBox
            {
                PlaceholderText = filters[i].Label, MaxWidth = 198, MinWidth = i == 0 ? 138 : 110,
                HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = new[] { filters[i].Label }, SelectedIndex = 0
            };
            AutomationProperties.SetName(combo, filters[i].Label);
            toolbar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            Grid.SetColumn(combo, i + 1);
            toolbar.Children.Add(combo);
            _filterControls.Add(combo);
        }
        _view = new DataGridCollectionView(_rows);
        _grid = new DataGrid
        {
            ItemsSource = _view,
            AutoGenerateColumns = false, IsReadOnly = true, CanUserSortColumns = true,
            CanUserReorderColumns = false, SelectionMode = DataGridSelectionMode.Single,
            HeadersVisibility = DataGridHeadersVisibility.Column
        };
        AutomationProperties.SetName(_grid, title);
        foreach (var column in columns)
        {
            var gridColumn = new DataGridTextColumn
            {
                Header = column.Header, Binding = new Binding(column.Property) { StringFormat = column.Format },
                SortMemberPath = column.Property,
                Width = column.Width > 0 ? new DataGridLength(column.Width) : new DataGridLength(-column.Width, DataGridLengthUnitType.Star),
                MinWidth = column.Width < 0 ? 120 : column.Width
            };
            _grid.Columns.Add(gridColumn);
        }

        _grid.SelectionChanged += (_, _) => UpdateButtons();
        _search.TextChanged += (_, _) => ApplyFilters();
        foreach (var combo in _filterControls) combo.SelectionChanged += (_, _) => ApplyFilters();
        UpdateButtons();

        var table = new Grid();
        table.Children.Add(_grid);
        table.Children.Add(_empty);
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*"), RowSpacing = 6 };
        layout.Children.Add(heading);
        AddRow(layout, toolbar, 1);
        AddRow(layout, _message, 2);
        AddRow(layout, table, 3);
        Content = layout;
    }

    public Task RefreshAsync() => RunAsync(LoadRowsAsync);

    private async Task LoadRowsAsync()
    {
        var rows = await _api.GetAsync<List<TRow>>(_route);
        _rows.Clear();
        _rows.AddRange(rows);
        for (var i = 0; i < _filters.Count; i++)
        {
            var combo = _filterControls[i];
            var previous = combo.SelectedItem as string;
            var spec = _filters[i];
            var options = new[] { spec.Label }.Concat(_rows.Select(spec.Value).Distinct().Order()).ToArray();
            combo.ItemsSource = options;
            combo.SelectedIndex = Math.Max(0, Array.IndexOf(options, previous));
        }
        ApplyFilters();
    }

    private void ApplyFilters()
    {
        var tokens = (_search.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var compare = CultureInfo.GetCultureInfo("ru-RU").CompareInfo;
        _view.Filter = item =>
        {
            if (item is not TRow row) return false;
            for (var i = 0; i < _filters.Count; i++)
                if (_filterControls[i].SelectedIndex > 0 &&
                    !string.Equals(_filters[i].Value(row), _filterControls[i].SelectedItem as string))
                    return false;

            var haystack = _searchText(row);
            return tokens.All(term => compare.IndexOf(haystack, term, CompareOptions.IgnoreCase) >= 0);
        };
        _empty.Text = _rows.Count == 0 ? "Записей пока нет" : "Записи по заданным условиям не найдены";
        _empty.IsVisible = !_busy && _view.Count == 0;
        UpdateButtons();
    }

    private Task EditAsync(TRow? row) => RunAsync(async () =>
    {
        var form = await _editor(row);
        var saved = await form.ShowAsync(_window, row is null ? "Добавить запись" : "Изменить запись",
            input => row is null ? _api.PostAsync(_route + "/add", input!) :
                _api.PostAsync(_route + "/edit", new Edit<TKey, TInput>(_key(row), input)));
        if (saved) await LoadRowsAsync();
    });

    private Task DeleteAsync() => RunAsync(async () =>
    {
        if (_grid.SelectedItem is not TRow row) return;
        var confirmed = await EditForm<bool>.ConfirmAsync(_window, _caption(row),
            () => _api.PostAsync(_route + "/delete", _key(row)!));
        if (confirmed) await LoadRowsAsync();
    });

    private async Task RunAsync(Func<Task> run)
    {
        if (_busy) return;
        _busy = true;
        _message.IsVisible = false;
        _empty.IsVisible = false;
        UpdateButtons();
        try
        {
            await run();
        }
        catch (ApiException ex)
        {
            if (ex.SessionExpired) await _window.ReturnToLoginAsync(ex.Message);
            else
            {
                _message.Text = ex.Message;
                _message.IsVisible = true;
            }
        }
        finally
        {
            _busy = false;
            _empty.IsVisible = !_message.IsVisible && _view.Count == 0;
            UpdateButtons();
        }
    }

    private void UpdateButtons()
    {
        foreach (var button in _buttons) button.IsEnabled = !_busy;
        if (_edit is not null) _edit.IsEnabled = !_busy && _grid.SelectedItem is TRow;
        if (_delete is not null) _delete.IsEnabled = !_busy && _grid.SelectedItem is TRow;
    }

    private Button AddButton(StackPanel target, string text, Func<Task> run)
    {
        var button = new Button { Content = text };
        button.Click += async (_, _) => await run();
        target.Children.Add(button);
        _buttons.Add(button);
        return button;
    }

    private static void AddRow(Grid grid, Control control, int row)
    {
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }
}

