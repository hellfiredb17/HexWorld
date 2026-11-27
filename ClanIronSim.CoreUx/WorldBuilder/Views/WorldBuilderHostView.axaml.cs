using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace ClanIronSim.CoreUx.WorldBuilder.Views;

public sealed partial class WorldBuilderHostView : UserControl
{
    /// <summary>Initializes the controls for the world builder host view.</summary>
    public WorldBuilderHostView()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
