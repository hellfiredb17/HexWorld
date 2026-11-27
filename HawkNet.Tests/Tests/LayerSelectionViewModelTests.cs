using Avalonia.Controls;
using HawkNet.CoreUx.Common.LayerSelection;
using HawkNet.CoreUx.Common.TextureSelection;
using Xunit;

namespace HawkNet.Tests;

public sealed class LayerSelectionViewModelTests
{
    /// <summary>Verifies that a new layer starts without a texture or attributes.</summary>
    [Fact]
    public async Task DefaultStateHasNoAttributesOrTexture()
    {
        var adapter = new RecordingPreviewAdapter();
        var viewModel = CreateViewModel(adapter);

        await viewModel.InitializeAsync();

        Assert.Empty(viewModel.Attributes);
        Assert.Equal("0 attributes", viewModel.AttributeCountText);
        Assert.Null(viewModel.SelectedTexturePath);
        Assert.Equal("None", viewModel.MaterialName);
        Assert.Null(adapter.AppliedPaths.Single());
    }

    /// <summary>Verifies that initial attributes retain their order while their types are normalized.</summary>
    [Fact]
    public void InitialStateNormalizesTypesAndPreservesOrder()
    {
        var adapter = new RecordingPreviewAdapter();
        var viewModel = CreateViewModel(adapter,
            new LayerAttributeDefinition("energy", "5"),
            new LayerAttributeDefinition("Unknown", "custom"));

        Assert.Equal("Layer 7", viewModel.HeaderText);
        Assert.Equal(["Energy", "Movement"], viewModel.Attributes.Select(attribute => attribute.Type));
        Assert.Equal(["5", "custom"], viewModel.Attributes.Select(attribute => attribute.Value));
        Assert.Equal("2 attributes", viewModel.AttributeCountText);
    }

    /// <summary>Verifies that adding, removing, and moving attributes preserves list order.</summary>
    [Fact]
    public void AddRemoveAndMoveMaintainOrderedAttributeList()
    {
        var viewModel = CreateViewModel(new RecordingPreviewAdapter(),
            new LayerAttributeDefinition("Movement", "one"),
            new LayerAttributeDefinition("Energy", "two"));

        viewModel.AddAttribute();
        LayerAttributeItemViewModel added = viewModel.Attributes[2];
        added.Type = "HitPoints";
        added.Value = "three";
        Assert.True(viewModel.MoveAttribute(added, 0));
        Assert.True(viewModel.RemoveAttribute(viewModel.Attributes[2]));

        Assert.Equal(["HitPoints", "Movement"], viewModel.Attributes.Select(attribute => attribute.Type));
        Assert.Equal(["three", "one"], viewModel.Attributes.Select(attribute => attribute.Value));
        Assert.Equal("2 attributes", viewModel.AttributeCountText);
    }

    /// <summary>Verifies that an attribute can move across several positions at once.</summary>
    [Fact]
    public void MoveAttributeCanCrossMultipleSlotsInOneOperation()
    {
        var viewModel = CreateViewModel(new RecordingPreviewAdapter(),
            new LayerAttributeDefinition("Movement", "first"),
            new LayerAttributeDefinition("Energy", "second"),
            new LayerAttributeDefinition("HitPoints", "third"));

        Assert.True(viewModel.MoveAttribute(viewModel.Attributes[0], 2));

        Assert.Equal(["second", "third", "first"], viewModel.Attributes.Select(attribute => attribute.Value));
    }

    /// <summary>Verifies that selecting a material updates both the preview and layer.</summary>
    [Fact]
    public async Task MaterialSelectionUpdatesPreviewAndCurrentLayer()
    {
        using var temp = new TemporaryDirectory();
        string texture = temp.Touch("forest.png");
        var adapter = new RecordingPreviewAdapter();
        var viewModel = CreateViewModel(adapter);

        Assert.True(await viewModel.ApplyTextureAsync(texture));

        Assert.Equal(Path.GetFullPath(texture), adapter.AppliedPaths.Single());
        Assert.Equal(Path.GetFullPath(texture), viewModel.CurrentLayer.TexturePath);
        Assert.Equal("forest.png", viewModel.MaterialName);
    }

    /// <summary>Verifies that loading the initial texture preserves the default footer text.</summary>
    [Fact]
    public async Task InitializationAppliesTextureWithoutReplacingDefaultFooterMessage()
    {
        using var temp = new TemporaryDirectory();
        string texture = temp.Touch("forest.png");
        var adapter = new RecordingPreviewAdapter();
        var viewModel = new LayerSelectionViewModel(new LayerSelectionContext(0, adapter, () => new RecordingPreviewAdapter())
        {
            InitialTexturePath = texture
        });

        await viewModel.InitializeAsync();

        Assert.Equal(Path.GetFullPath(texture), adapter.AppliedPaths.Single());
        Assert.Equal("Layer details return when closed", viewModel.StatusMessage);
    }

    /// <summary>Verifies that a preview failure restores the previous material.</summary>
    [Fact]
    public async Task PreviewFailureRestoresPreviousMaterial()
    {
        using var temp = new TemporaryDirectory();
        string previous = temp.Touch("previous.png");
        string rejected = temp.Touch("rejected.png");
        var adapter = new RecordingPreviewAdapter { RejectedPath = Path.GetFullPath(rejected) };
        var viewModel = CreateViewModel(adapter);
        Assert.True(await viewModel.ApplyTextureAsync(previous));

        Assert.False(await viewModel.ApplyTextureAsync(rejected));

        Assert.Equal(Path.GetFullPath(previous), viewModel.SelectedTexturePath);
        Assert.Contains("preview update failed", viewModel.StatusMessage, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Verifies that update and close events carry immutable snapshots in attribute order.</summary>
    [Fact]
    public void UpdateAndCloseEmitImmutableOrderedSnapshots()
    {
        var viewModel = CreateViewModel(new RecordingPreviewAdapter(),
            new LayerAttributeDefinition("Movement", "1"));
        var events = new List<LayerUpdatedEventArgs>();
        int closeRequests = 0;
        viewModel.Updated += (_, args) => events.Add(args);
        viewModel.CloseRequested += (_, _) => closeRequests++;

        viewModel.Commit(LayerUpdateReason.Update);
        viewModel.Attributes[0].Value = "changed";
        viewModel.RequestClose();

        Assert.Equal([LayerUpdateReason.Update, LayerUpdateReason.Close], events.Select(item => item.Reason));
        Assert.Equal("1", events[0].Layer.Attributes[0].Value);
        Assert.Equal("changed", events[1].Layer.Attributes[0].Value);
        Assert.Equal(1, closeRequests);
    }

    /// <summary>Verifies that the layer context accepts signed layer numbers and rejects missing dependencies.</summary>
    [Fact]
    public void ContextAcceptsSignedLayersAndRejectsNullDependencies()
    {
        var adapter = new RecordingPreviewAdapter();

        Assert.Equal(-1, new LayerSelectionContext(-1, adapter, () => adapter).LayerNumber);
        Assert.Throws<ArgumentNullException>(() => new LayerSelectionContext(0, null!, () => adapter));
        Assert.Throws<ArgumentNullException>(() => new LayerSelectionContext(0, adapter, null!));
    }

    private static LayerSelectionViewModel CreateViewModel(
        RecordingPreviewAdapter adapter,
        params LayerAttributeDefinition[] attributes) =>
        new(new LayerSelectionContext(7, adapter, () => new RecordingPreviewAdapter())
        {
            InitialAttributes = attributes
        });

    private sealed class RecordingPreviewAdapter : ITexturePreviewAdapter
    {
        public Control PreviewControl { get; } = new Border();

        public List<string?> AppliedPaths { get; } = [];

        public string? RejectedPath { get; init; }

        /// <summary>Records the requested preview texture unless the test rejects it.</summary>
        public ValueTask ApplyTextureAsync(string? texturePath, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (RejectedPath is not null && string.Equals(RejectedPath, texturePath, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Renderer rejected texture.");
            }

            AppliedPaths.Add(texturePath);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        /// <summary>Creates an isolated directory for the test's files.</summary>
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"hawknet-layer-selector-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        /// <summary>Creates a file in the test directory and returns its path.</summary>
        public string Touch(string name)
        {
            string path = System.IO.Path.Combine(Path, name);
            File.WriteAllBytes(path, []);
            return path;
        }

        /// <summary>Removes the test directory and all files created under it.</summary>
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
