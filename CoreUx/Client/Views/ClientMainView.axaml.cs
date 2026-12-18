using Avalonia.Controls;
using HawkNet.CoreUx.Client.ViewModels;

namespace HawkNet.CoreUx.Client.Views;

public partial class ClientMainView : Window
{
    /// <summary>Initializes the controls for the client main view.</summary>
    public ClientMainView()
    {
        InitializeComponent();
        Closed += (_, _) =>
        {
            if (DataContext is ClientMainViewModel { CurrentViewModel: SpawnQueueViewModel waiting })
            {
                waiting.CancelCommand.Execute(null);
            }
        };
    }
}
