using ECommons.Configuration;
using YamlDotNet.Serialization;

namespace ComplexTweaks.Configuration;

public class YamlFactory : DefaultSerializationFactory, ISerializationFactory
{
	public new string DefaultConfigFileName => "ezAutomaton.yaml";

	public new T Deserialize<T>(string inputData)
	{
		return new DeserializerBuilder().IgnoreUnmatchedProperties().Build().Deserialize<T>(inputData);
	}

	public new string Serialize(object s, bool prettyPrint)
	{
		return new SerializerBuilder().Build().Serialize(s);
	}
}
