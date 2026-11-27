using HawkNet.CoreUx.Common.ViewModels;
using Xunit;

namespace HawkNet.Tests
{
	public class LoadingScreenViewModelTests
	{
		/// <summary>Verifies that the loading screen retains its custom text and initially hides an unspecified image.</summary>
		[Fact]
		public void ConstructorStoresCustomTextAndDefaultsImageToHidden()
		{
			var viewModel = new LoadingScreenViewModel(
				"Loading Match",
				"Preparing the next state.");

			Assert.Equal("Loading Match", viewModel.HeaderText);
			Assert.Equal("Preparing the next state.", viewModel.ContentText);
			Assert.Null(viewModel.ImageKey);
			Assert.False(viewModel.HasImage);
		}
	}
}
