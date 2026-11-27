using Avalonia.Controls;
using HawkNet.CoreUx.Common.Services;
using HawkNet.CoreUx.Common.ViewModels;
using Xunit;

namespace HawkNet.Tests
{
	public class MainMenuViewModelTests
	{
		/// <summary>Verifies that the create-server command raises its navigation request.</summary>
		[Fact]
		public void CreateServerCommandRaisesCreateServerRequested()
		{
			var viewModel = new MainMenuViewModel();
			var raised = false;
			viewModel.CreateServerRequested += (_, _) => raised = true;

			viewModel.CreateServerCommand.Execute(null);

			Assert.True(raised);
		}

		/// <summary>Verifies that the find-lobby command raises its navigation request.</summary>
		[Fact]
		public void FindLobbyCommandRaisesFindLobbyRequested()
		{
			var viewModel = new MainMenuViewModel();
			var raised = false;
			viewModel.FindLobbyRequested += (_, _) => raised = true;

			viewModel.FindLobbyCommand.Execute(null);

			Assert.True(raised);
		}

		/// <summary>Verifies that optional tools appear in order and identify the requested tool on selection.</summary>
		[Fact]
		public void OptionalToolsAreOrderedAndRaiseRequestedTool()
		{
			var later = new FakeTool("later", "Later", 20);
			var earlierB = new FakeTool("b", "Earlier B", 10);
			var earlierA = new FakeTool("a", "Earlier A", 10);
			var viewModel = new MainMenuViewModel([later, earlierB, earlierA]);
			ICoreUxTool? requested = null;
			viewModel.ToolRequested += tool => requested = tool;

			Assert.Equal(["a", "b", "later"], viewModel.Tools.Select(tool => tool.Id));

			viewModel.Tools[0].OpenCommand.Execute(null);

			Assert.Same(earlierA, requested);
		}

		/// <summary>Verifies that the menu has no optional entries when no tools are supplied.</summary>
		[Fact]
		public void NoToolsProducesNoOptionalMenuEntries()
		{
			Assert.Empty(new MainMenuViewModel().Tools);
		}

		/// <summary>Supplies a named menu tool with a predictable position for navigation tests.</summary>
		private sealed class FakeTool(string id, string displayName, int order) : ICoreUxTool
		{
			public string Id { get; } = id;
			public string DisplayName { get; } = displayName;
			public int Order { get; } = order;
			/// <summary>Returns a test control for tool navigation.</summary>
			public Control CreateView(Action close) => new Border();
		}
	}
}
