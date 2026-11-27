using HawkNet.Core;
using Xunit;

namespace HawkNet.Tests
{
	public class LoggingTests
	{
		/// <summary>Verifies that the network logger honors its minimum severity.</summary>
		[Fact]
		public void NetLoggerRespectsMinimumLevel()
		{
			var logger = new NetLogger(HawkNetLogLevel.Warning);

			Assert.False(logger.IsEnabled(HawkNetLogLevel.Information));
			Assert.True(logger.IsEnabled(HawkNetLogLevel.Warning));
			Assert.True(logger.IsEnabled(HawkNetLogLevel.Error));
		}

		/// <summary>Verifies that the null logger disables every log level.</summary>
		[Fact]
		public void NullLoggerDisablesAllLevels()
		{
			Assert.False(NullLogger.Instance.IsEnabled(HawkNetLogLevel.Critical));
		}

		/// <summary>Verifies that a supplied log tag prefixes the message text.</summary>
		[Fact]
		public void LogWithTagPrefixesMessageBodyWithTag()
		{
			var logger = new NetLogger();

			string output = CaptureConsoleOutput(() => logger.Log("hello", "ConnectionManager"));

			Assert.Contains("[ConnectionManager]: hello", output);
		}

		/// <summary>Verifies that an empty or whitespace-only log tag omits the prefix.</summary>
		[Fact]
		public void LogWithNullOrWhitespaceTagOmitsTagPrefix()
		{
			var logger = new NetLogger();

			string nullTagOutput = CaptureConsoleOutput(() => logger.Log("plain", null));
			string whitespaceTagOutput = CaptureConsoleOutput(() => logger.Log("plain", "   "));

			Assert.Contains("plain", nullTagOutput);
			Assert.DoesNotContain("[]:", nullTagOutput);
			Assert.Contains("plain", whitespaceTagOutput);
			Assert.DoesNotContain("[]:", whitespaceTagOutput);
		}

		/// <summary>Verifies that error output includes the stack frame of its caller.</summary>
		[Fact]
		public void ErrorPrintsCurrentStackTrace()
		{
			var logger = new NetLogger();

			string output = CaptureConsoleOutput(() => logger.Error("failed", "Test"));

			Assert.Contains("[Test]: failed", output);
			Assert.Contains(nameof(ErrorPrintsCurrentStackTrace), output);
		}

		/// <summary>Verifies that exception output includes the exception details.</summary>
		[Fact]
		public void ExceptionPrintsExceptionDetails()
		{
			var logger = new NetLogger();
			var exception = new InvalidOperationException("boom");

			string output = CaptureConsoleOutput(() => logger.Exception(exception, "failed", "Test"));

			Assert.Contains("[Test]: failed", output);
			Assert.Contains("System.InvalidOperationException", output);
			Assert.Contains("boom", output);
		}

		private static string CaptureConsoleOutput(Action action)
		{
			var originalOut = Console.Out;
			using var writer = new StringWriter();
			try
			{
				Console.SetOut(writer);
				action();
			}
			finally
			{
				Console.SetOut(originalOut);
			}

			return writer.ToString();
		}
	}
}
