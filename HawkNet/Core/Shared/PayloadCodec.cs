using System.Text.Json;

namespace HawkNet.Core.Shared
{
	public interface IPayloadCodec
	{
		/// <summary>Serializes the supplied value to a packet payload.</summary>
		byte[] Encode<T>(T value);
		/// <summary>Deserializes the payload into the requested value.</summary>
		T Decode<T>(byte[] payload);
		/// <summary>Attempts to deserialize the payload and returns true on success.</summary>
		bool TryDecode<T>(byte[] payload, out T value);
	}

	public sealed class JsonPayloadCodec : IPayloadCodec
	{
		private readonly JsonSerializerOptions _options;

		/// <summary>Creates a JSON payload codec using the supplied serializer options or its defaults.</summary>
		public JsonPayloadCodec(JsonSerializerOptions? options = null)
		{
			_options = options ?? CreateDefaultOptions();
		}

		/// <summary>Serializes the supplied value to a packet payload.</summary>
		public byte[] Encode<T>(T value)
		{
			if(value is null)
			{
				throw new ArgumentNullException(nameof(value));
			}

			return JsonSerializer.SerializeToUtf8Bytes(value, _options);
		}

		/// <summary>Deserializes the payload into the requested value.</summary>
		public T Decode<T>(byte[] payload)
		{
			HawkNet.Core.Guard.NotNull(payload);

			return JsonSerializer.Deserialize<T>(payload, _options)
				?? throw new InvalidOperationException($"Payload for '{typeof(T).Name}' was empty.");
		}

		/// <summary>Attempts to deserialize the payload and returns true on success.</summary>
		public bool TryDecode<T>(byte[] payload, out T value)
		{
			value = default!;
			if(payload is null)
			{
				return false;
			}

			try
			{
				var decoded = JsonSerializer.Deserialize<T>(payload, _options);
				if(decoded is null)
				{
					return false;
				}

				value = decoded;
				return true;
			}
			catch(JsonException)
			{
				return false;
			}
		}

		private static JsonSerializerOptions CreateDefaultOptions()
		{
			return new JsonSerializerOptions
			{
				PropertyNameCaseInsensitive = true
			};
		}
	}
}
