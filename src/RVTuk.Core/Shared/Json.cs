using System.IO;
using System.Text;

#if NETFRAMEWORK
using System.Runtime.Serialization.Json;
#else
using System.Text.Json;
#endif

namespace RVTuk.Core.Shared
{
    /// <summary>JSON both frameworks read and write alike (DataContractJsonSerializer on net48).</summary>
    internal static class Json
    {
        public static string Write<T>(T value)
        {
#if NETFRAMEWORK
            using var ms = new MemoryStream();
            new DataContractJsonSerializer(typeof(T)).WriteObject(ms, value);
            return Encoding.UTF8.GetString(ms.ToArray());
#else
            return JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true });
#endif
        }

        public static T? Read<T>(string json) where T : class
        {
#if NETFRAMEWORK
            using var ms = new MemoryStream(Encoding.UTF8.GetBytes(json));
            return (T?)new DataContractJsonSerializer(typeof(T)).ReadObject(ms);
#else
            return JsonSerializer.Deserialize<T>(json);
#endif
        }
    }
}
