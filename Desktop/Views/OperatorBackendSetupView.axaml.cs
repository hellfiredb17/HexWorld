using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using HawkNet.Backend;

namespace HawkNet.Desktop.Views;

internal sealed partial class OperatorBackendSetupView : UserControl
{
    private readonly Operator _operatorClient;
    private readonly string _configPath;
    private readonly Dictionary<string, TextBox> _fields = new();
    private readonly Dictionary<string, Dictionary<string, string>> _draftFields = new();
    private string _displayedProviderId = string.Empty;

    internal event Action? Closed;

    internal OperatorBackendSetupView(Operator operatorClient, string configPath)
    {
        _operatorClient = operatorClient;
        _configPath = configPath;
        InitializeComponent();

        CancelButton.IsVisible = operatorClient.IsReady;
        var handlers = operatorClient.BackendHandlers.ToArray();
        var options = handlers.Select(handler => new ComboBoxItem
        {
            Content = handler.DisplayName,
            Tag = handler
        }).ToArray();

        JsonElement? existing = operatorClient.BackendConfig;
        ProviderName.Text = ReadString(existing, "provider");
        int selectedIndex = Array.FindIndex(handlers, handler => string.Equals(
            handler.ProviderId, operatorClient.ConfiguredProviderId, StringComparison.OrdinalIgnoreCase));
        if (selectedIndex >= 0)
        {
            IOperatorBackendHandler handler = handlers[selectedIndex];
            _draftFields.Add(handler.ProviderId, handler.Fields.ToDictionary(
                field => field.JsonName, field => ReadString(existing, field.JsonName)));
        }

        SignInTypes.ItemsSource = options;
        SignInTypes.SelectedIndex = options.Length == 0 ? -1 : Math.Max(0, selectedIndex);
        SaveButton.IsEnabled = options.Length > 0;
    }

    internal void ShowError(string message)
    {
        SetupError.Text = message;
        SetupError.IsVisible = true;
    }

    private static string ReadString(JsonElement? config, string name)
    {
        return config is { ValueKind: JsonValueKind.Object } value
            && value.TryGetProperty(name, out var property)
            && property.ValueKind == JsonValueKind.String
            ? property.GetString() ?? string.Empty
            : string.Empty;
    }

    private void SignInTypeChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (SignInTypes.SelectedItem is not ComboBoxItem { Tag: IOperatorBackendHandler handler })
        {
            return;
        }

        if (_fields.Count > 0)
        {
            _draftFields[_displayedProviderId] = _fields.ToDictionary(
                entry => entry.Key, entry => entry.Value.Text ?? string.Empty);
        }

        SetupError.IsVisible = false;
        _displayedProviderId = handler.ProviderId;
        _draftFields.TryGetValue(handler.ProviderId, out var draft);
        _fields.Clear();
        CredentialFields.Children.Clear();
        foreach (OperatorBackendField field in handler.Fields)
        {
            var input = new TextBox
            {
                Text = draft?.GetValueOrDefault(field.JsonName),
                IsUndoEnabled = !field.IsSensitive
            };
            if (field.IsSensitive)
            {
                input.PasswordChar = '●';
            }

            AutomationProperties.SetName(input, field.Label);
            _fields.Add(field.JsonName, input);
            CredentialFields.Children.Add(new TextBlock { Text = field.Label });
            CredentialFields.Children.Add(input);
        }
    }

    private async void SaveClicked(object? sender, RoutedEventArgs args)
    {
        IsEnabled = false;
        SetupError.IsVisible = false;
        try
        {
            var values = _fields.ToDictionary(entry => entry.Key, entry => entry.Value.Text ?? string.Empty);
            ResponseStatus status = await _operatorClient.SaveBackendAsync(
                _configPath, _displayedProviderId, ProviderName.Text ?? string.Empty, values);
            if (!status.Success)
            {
                SetupError.Text = status.ErrorMessage;
                SetupError.IsVisible = true;
                return;
            }

            Closed?.Invoke();
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private void CancelClicked(object? sender, RoutedEventArgs args) => Closed?.Invoke();
}
