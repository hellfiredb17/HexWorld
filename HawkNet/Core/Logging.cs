/*
 * Owner: Duncan Budinger
 * Project: HawkNet
 */

namespace HawkNet.Core
{
	public enum HawkNetLogLevel
	{
		Trace = 0,
		Debug = 1,
		Information = 2,
		Warning = 3,
		Error = 4,
		Critical = 5,
		None = 6
	}

	public interface ILogger
	{
		/// <summary>Writes an informational message with the optional tag.</summary>
		void Log(string message, string? tag = null);
		/// <summary>Writes a debug message with the optional tag.</summary>
		void DebugLog(string message, string? tag = null);
		/// <summary>Writes a warning with the optional tag.</summary>
		void Warning(string message, string? tag = null);
		/// <summary>Reports an error with the optional tag.</summary>
		void Error(string message, string? tag = null);
		/// <summary>Reports the exception with its accompanying message and tag.</summary>
		void Exception(Exception exception, string? message = null, string? tag = null);
	}

	public sealed class NullLogger : ILogger
	{
		public static NullLogger Instance { get; } = new();

		private NullLogger()
		{
		}

		/// <summary>Returns false for every log level.</summary>
		public bool IsEnabled(HawkNetLogLevel level)
		{
			return false;
		}

		/// <summary>Discards the informational message.</summary>
		public void Log(string message, string? tag = null)
		{
		}

		/// <summary>Discards the debug message.</summary>
		public void DebugLog(string message, string? tag = null)
		{
		}

		/// <summary>Discards the warning.</summary>
		public void Warning(string message, string? tag = null)
		{
		}

		/// <summary>Discards the error.</summary>
		public void Error(string message, string? tag = null)
		{
		}

		/// <summary>Discards the exception.</summary>
		public void Exception(Exception exception, string? message = null, string? tag = null)
		{
		}
	}

	public sealed class NetLogger : ILogger
	{
		private readonly HawkNetLogLevel _minimumLevel;

		/// <summary>Creates a logger that emits messages at or above the minimum severity.</summary>
		public NetLogger(HawkNetLogLevel minimumLevel = HawkNetLogLevel.Information)
		{
			_minimumLevel = minimumLevel;
		}

		/// <summary>Returns whether the logger accepts messages at the supplied level.</summary>
		public bool IsEnabled(HawkNetLogLevel level)
		{
			return level >= _minimumLevel && _minimumLevel != HawkNetLogLevel.None;
		}

		/// <summary>Writes an informational message with the optional tag.</summary>
		public void Log(string message, string? tag = null)
		{
			Write(HawkNetLogLevel.Information, message, tag);
		}

		/// <summary>Writes a debug message with the optional tag.</summary>
		public void DebugLog(string message, string? tag = null)
		{
			Write(HawkNetLogLevel.Debug, message, tag);
		}

		/// <summary>Writes a warning with the optional tag.</summary>
		public void Warning(string message, string? tag = null)
		{
			Write(HawkNetLogLevel.Warning, message, tag);
		}

		/// <summary>Reports an error with the optional tag.</summary>
		public void Error(string message, string? tag = null)
		{
			Write(HawkNetLogLevel.Error, message, tag, Environment.StackTrace);
		}

		/// <summary>Reports the exception with its accompanying message and tag.</summary>
		public void Exception(Exception exception, string? message = null, string? tag = null)
		{
			string output = string.IsNullOrWhiteSpace(message)
				? exception.ToString()
				: $"{message}{Environment.NewLine}{exception}";
			Write(HawkNetLogLevel.Error, output, tag);
		}

		private void Write(HawkNetLogLevel level, string message, string? tag, string? stackTrace = null)
		{
			if(!IsEnabled(level))
			{
				return;
			}

			string timestamp = DateTime.UtcNow.ToString("O");
			string formattedMessage = FormatMessage(message, tag);
			Console.WriteLine($"[{timestamp}] [{level}] {formattedMessage}");
			if(!string.IsNullOrWhiteSpace(stackTrace))
			{
				Console.WriteLine(stackTrace);
			}
		}

		private static string FormatMessage(string message, string? tag)
		{
			if(string.IsNullOrWhiteSpace(tag))
			{
				return message;
			}

			return $"[{tag.Trim()}]: {message}";
		}
	}
}
