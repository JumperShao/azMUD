using System.Text.Json.Serialization;

namespace AzMud.ZScript.Runtime;

/// <summary>
/// Source-generated System.Text.Json metadata for the few fixed shapes zScript serializes (the app is published
/// trimmed, where reflection-based serialization is disabled). JSON of arbitrary script values goes through
/// <see cref="ZFormat"/>, which writes and reads it without serializer metadata.
/// </summary>
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(string[]))]
internal sealed partial class ZScriptJsonContext : JsonSerializerContext;
