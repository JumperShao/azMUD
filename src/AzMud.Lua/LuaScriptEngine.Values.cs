using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AzMud.Core.Model;
using KeraLua;
using LuaState = KeraLua.Lua;

namespace AzMud.Lua;

public sealed partial class LuaScriptEngine
{
    private const int MaxDepth = 100;

    // ================================================================== Lua → .NET

    /// <summary>
    /// Converts the Lua value at <paramref name="index"/> to a .NET value: nil → null, booleans, integers → long,
    /// floats → double, strings, settings objects → <see cref="SettingItem"/>, sequences → <see cref="List{T}"/>,
    /// other tables → <see cref="Dictionary{TKey,TValue}"/> (string keys). Functions and userdata become null.
    /// </summary>
    internal object? ToObject(LuaState L, int index, int depth = 0)
    {
        index = L.AbsIndex(index);
        switch (L.Type(index))
        {
            case LuaType.Boolean: return L.ToBoolean(index);
            case LuaType.Number: return L.IsInteger(index) ? (object)L.ToInteger(index) : L.ToNumber(index);
            case LuaType.String: return L.ToString(index, false);
            case LuaType.Table:
                if (TryGetSetting(L, index) is { } item) return item;
                if (IsRegistryValue(L, index, _jsonNullRef)) return null;
                if (depth > MaxDepth) throw new LuaApiException("table is nested too deeply (does it contain a cycle?)");
                return TableToObject(L, index, depth);
            default: return null;
        }
    }

    private object TableToObject(LuaState L, int index, int depth)
    {
        L.CheckStack(4);
        var n = L.RawLen(index);
        var count = 0;
        L.PushNil();
        while (L.Next(index))
        {
            count++;
            L.Pop(1);
        }
        var marker = JsonMarker(L, index);
        if (marker == "array" || (marker != "object" && n > 0 && count == n) || (marker != "object" && count == 0))
        {
            var list = new List<object?>(n);
            for (var i = 1; i <= n; i++)
            {
                L.RawGetInteger(index, i);
                list.Add(ToObject(L, -1, depth + 1));
                L.Pop(1);
            }
            return list;
        }
        var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
        L.PushNil();
        while (L.Next(index))
        {
            var key = L.Type(-2) switch
            {
                LuaType.String => L.ToString(-2, false),
                LuaType.Number => NumberText(L, -2),
                LuaType.Boolean => L.ToBoolean(-2) ? "true" : "false",
                _ => null,
            };
            if (key is not null) dict[key] = ToObject(L, -1, depth + 1);
            L.Pop(1);
        }
        return dict;
    }

    /// <summary>"array"/"object" if the table has the azmud.json.array/object marker metatable.</summary>
    private string? JsonMarker(LuaState L, int index)
    {
        if (!L.GetMetaTable(index)) return null;
        string? result = null;
        if (IsRegistryValue(L, -1, _jsonArrayRef)) result = "array";
        else if (IsRegistryValue(L, -1, _jsonObjectRef)) result = "object";
        L.Pop(1);
        return result;
    }

    // ================================================================== .NET → Lua

    /// <summary>Pushes a .NET value (see <see cref="ToObject"/> for the mapping; any enumerable becomes a sequence).</summary>
    internal void PushValue(LuaState L, object? value, int depth = 0)
    {
        if (depth > MaxDepth) throw new LuaApiException("value is nested too deeply to convert to Lua");
        L.CheckStack(4);
        switch (value)
        {
            case null: L.PushNil(); return;
            case string s: L.PushString(s); return;
            case bool b: L.PushBoolean(b); return;
            case char c: L.PushString(c.ToString()); return;
            case double d: L.PushNumber(d); return;
            case float f: L.PushNumber(f); return;
            case decimal m: L.PushNumber((double)m); return;
            case SettingItem item: PushSetting(L, item); return;
            case JsonElement e: PushJson(L, e, depth); return;
            case Enum en: L.PushString(en.ToString()); return;
        }
        if (ZScriptValues.IsInteger(value))
        {
            L.PushInteger(Convert.ToInt64(value, CultureInfo.InvariantCulture));
            return;
        }
        if (ZScriptValues.AsDictionary(value) is { } dict)
        {
            L.CreateTable(0, dict.Count);
            foreach (var kv in dict)
            {
                L.PushString(kv.Key);
                PushValue(L, kv.Value, depth + 1);
                L.RawSet(-3);
            }
            return;
        }
        if (value is IEnumerable enumerable)
        {
            L.NewTable();
            var i = 0;
            foreach (var item in enumerable)
            {
                PushValue(L, item, depth + 1);
                L.RawSetInteger(-2, ++i);
            }
            return;
        }
        L.PushString(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
    }

    // ================================================================== JSON

    private void PushJson(LuaState L, JsonElement e, int depth)
    {
        if (depth > MaxDepth) throw new LuaApiException("JSON is nested too deeply");
        L.CheckStack(4);
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                L.NewTable();
                foreach (var p in e.EnumerateObject())
                {
                    if (p.Value.ValueKind == JsonValueKind.Null) continue;
                    L.PushString(p.Name);
                    PushJson(L, p.Value, depth + 1);
                    L.RawSet(-3);
                }
                break;
            case JsonValueKind.Array:
                L.NewTable();
                var i = 0;
                foreach (var item in e.EnumerateArray())
                {
                    i++;
                    if (item.ValueKind == JsonValueKind.Null) continue;
                    PushJson(L, item, depth + 1);
                    L.RawSetInteger(-2, i);
                }
                break;
            case JsonValueKind.String: L.PushString(e.GetString()); break;
            case JsonValueKind.Number:
                if (e.TryGetInt64(out var l)) L.PushInteger(l);
                else L.PushNumber(e.GetDouble());
                break;
            case JsonValueKind.True: L.PushBoolean(true); break;
            case JsonValueKind.False: L.PushBoolean(false); break;
            default: L.PushNil(); break;
        }
    }

    private static readonly JsonDocumentOptions JsonReadOptions = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    /// <summary>Parses JSON and pushes the result. Throws <see cref="JsonException"/> on invalid input.</summary>
    private void PushJsonText(LuaState L, string json)
    {
        using var doc = JsonDocument.Parse(json, JsonReadOptions);
        PushJson(L, doc.RootElement, 0);
    }

    /// <summary>Encodes the Lua value at <paramref name="index"/> as JSON.</summary>
    internal string EncodeJson(LuaState L, int index, bool pretty)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = pretty, SkipValidation = false }))
            WriteJson(L, L.AbsIndex(index), w, 0);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private void WriteJson(LuaState L, int index, Utf8JsonWriter w, int depth)
    {
        if (depth > MaxDepth) throw new LuaApiException("json.encode: value is nested too deeply (does it contain a cycle?)");
        L.CheckStack(4);
        switch (L.Type(index))
        {
            case LuaType.Nil or LuaType.None: w.WriteNullValue(); return;
            case LuaType.Boolean: w.WriteBooleanValue(L.ToBoolean(index)); return;
            case LuaType.Number:
                if (L.IsInteger(index)) w.WriteNumberValue(L.ToInteger(index));
                else
                {
                    var d = L.ToNumber(index);
                    if (double.IsFinite(d)) w.WriteNumberValue(d);
                    else w.WriteNullValue();
                }
                return;
            case LuaType.String: w.WriteStringValue(L.ToString(index, false)); return;
            case LuaType.Table:
                if (IsRegistryValue(L, index, _jsonNullRef)) { w.WriteNullValue(); return; }
                if (TryGetSetting(L, index) is { } item) { w.WriteStringValue(item.Name); return; }
                WriteJsonTable(L, index, w, depth);
                return;
            default:
                throw new LuaApiException($"json.encode: cannot encode a {L.TypeName(index)} value");
        }
    }

    private void WriteJsonTable(LuaState L, int index, Utf8JsonWriter w, int depth)
    {
        var n = L.RawLen(index);
        var count = 0;
        L.PushNil();
        while (L.Next(index))
        {
            count++;
            L.Pop(1);
        }
        var marker = JsonMarker(L, index);
        var isArray = marker == "array" || (marker != "object" && n > 0 && count == n);
        if (isArray)
        {
            w.WriteStartArray();
            for (var i = 1; i <= n; i++)
            {
                L.RawGetInteger(index, i);
                WriteJson(L, L.GetTop(), w, depth + 1);
                L.Pop(1);
            }
            w.WriteEndArray();
            return;
        }
        // Keys are written in sorted order so that output is deterministic.
        var keys = new List<(string Text, object Raw)>(count);
        L.PushNil();
        while (L.Next(index))
        {
            switch (L.Type(-2))
            {
                case LuaType.String: keys.Add((L.ToString(-2, false)!, L.ToString(-2, false)!)); break;
                case LuaType.Number:
                    keys.Add((NumberText(L, -2), L.IsInteger(-2) ? L.ToInteger(-2) : L.ToNumber(-2)));
                    break;
                case LuaType.Boolean: keys.Add((L.ToBoolean(-2) ? "true" : "false", L.ToBoolean(-2))); break;
                default: throw new LuaApiException($"json.encode: cannot use a {L.TypeName(-2)} as an object key");
            }
            L.Pop(1);
        }
        keys.Sort((a, b) => string.CompareOrdinal(a.Text, b.Text));
        w.WriteStartObject();
        foreach (var (text, raw) in keys)
        {
            switch (raw)
            {
                case string s: L.PushString(s); break;
                case long l: L.PushInteger(l); break;
                case double d: L.PushNumber(d); break;
                case bool b: L.PushBoolean(b); break;
            }
            L.RawGet(index);
            w.WritePropertyName(text);
            WriteJson(L, L.GetTop(), w, depth + 1);
            L.Pop(1);
        }
        w.WriteEndObject();
    }

    // ================================================================== settings object proxies

    private readonly List<SettingItem?> _handleItems = [null];
    private readonly Dictionary<SettingItem, int> _handles = new(ReferenceEqualityComparer.Instance);

    private int HandleOf(SettingItem item)
    {
        if (_handles.TryGetValue(item, out var h)) return h;
        h = _handleItems.Count;
        _handleItems.Add(item);
        _handles[item] = h;
        return h;
    }

    private SettingItem ItemOf(LuaState L, int index, string fn)
    {
        if (L.Type(index) == LuaType.Number)
        {
            var h = L.ToInteger(index);
            if (h > 0 && h < _handleItems.Count && _handleItems[(int)h] is { } item) return item;
        }
        throw new LuaApiException($"{fn}: invalid settings object");
    }

    /// <summary>Pushes the (cached) Lua proxy object for a setting, or nil.</summary>
    private void PushSetting(LuaState L, SettingItem? item)
    {
        if (item is null)
        {
            L.PushNil();
            return;
        }
        var h = HandleOf(item);
        L.CheckStack(6);
        L.RawGetInteger(LuaRegistry.Index, _objCacheRef);
        var cache = L.GetTop();
        if (L.RawGetInteger(cache, h) == LuaType.Table)
        {
            L.Remove(cache);
            return;
        }
        L.Pop(1);
        L.CreateTable(0, 1);
        L.RawGetInteger(LuaRegistry.Index, _handleKeyRef);
        L.PushInteger(h);
        L.RawSet(-3);
        L.RawGetInteger(LuaRegistry.Index, _objMetaRef);
        L.SetMetaTable(-2);
        L.PushCopy(-1);
        L.RawSetInteger(cache, h);
        L.Remove(cache);
    }

    /// <summary>If the value at <paramref name="index"/> is a settings proxy, returns its setting.</summary>
    private SettingItem? TryGetSetting(LuaState L, int index)
    {
        index = L.AbsIndex(index);
        if (L.Type(index) != LuaType.Table) return null;
        L.CheckStack(2);
        L.RawGetInteger(LuaRegistry.Index, _handleKeyRef);
        L.RawGet(index);
        SettingItem? item = null;
        if (L.Type(-1) == LuaType.Number)
        {
            var h = L.ToInteger(-1);
            if (h > 0 && h < _handleItems.Count) item = _handleItems[(int)h];
        }
        L.Pop(1);
        return item;
    }
}
