using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using I18nTranslator.Models;

namespace I18nTranslator.Services;

/// <summary>
/// İngilizce referans dosyasının anahtar/yapısını esas alır; hedef dil dosyası bu yapıya
/// göre okunur ve yine bu yapıya göre (aynı anahtar sırası, aynı girinti) geri yazılır.
/// </summary>
public static class I18nJsonService
{
    public static JsonNode LoadRoot(string path)
    {
        var text = File.ReadAllText(path, Encoding.UTF8);
        return LoadRootFromString(text);
    }

    /// <summary>
    /// Doğrudan JsonNode.Parse KULLANMIYORUZ: System.Text.Json'da bir obje içinde aynı anahtar
    /// birden fazla geçerse (geçerli JSON, ama veri hatası — örn. admin panelin en.json'ında
    /// "recipients" iki kez var) JsonNode bunu Parse anında sessizce kabul eder, ama ilk
    /// numaralandırmada (foreach/AsObject) "An item with the same key has already been added"
    /// hatasıyla patlar. Tarayıcıdaki gerçek uygulama (JS JSON.parse / obje literal) aynı durumda
    /// sessizce SON değeri kullanır — biz de JsonDocument üzerinden elle ağacı kurup aynı
    /// "son yazan kazanır" davranışını taklit ediyoruz, böylece hem çökmüyoruz hem üretimdeki
    /// gerçek davranışla tutarlı kalıyoruz.
    /// </summary>
    public static JsonNode LoadRootFromString(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return ConvertElement(doc.RootElement) ?? throw new InvalidDataException("Geçerli bir JSON içermiyor.");
    }

    private static JsonNode? ConvertElement(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var obj = new JsonObject();
                foreach (var prop in element.EnumerateObject())
                    obj[prop.Name] = ConvertElement(prop.Value); // indeksleyici: tekrar eden anahtarda üzerine yazar, Add gibi patlamaz
                return obj;
            case JsonValueKind.Array:
                var arr = new JsonArray();
                foreach (var item in element.EnumerateArray())
                    arr.Add(ConvertElement(item));
                return arr;
            case JsonValueKind.Null:
                return null;
            default:
                return JsonValue.Create(element.Clone()); // string/sayı/bool: orijinal metin temsilini birebir korur
        }
    }

    /// <summary>
    /// İngilizce ağacını (yalnız string yapraklar) düzleştirir; her anahtar için hedef ağaçtaki
    /// mevcut değeri (varsa) eşleştirir. Hedefte yoksa boş başlatılır (personel doldurur).
    /// </summary>
    public static List<TranslationRow> BuildRows(JsonNode englishRoot, JsonNode? targetRoot)
    {
        var rows = new List<TranslationRow>();
        Walk(englishRoot, "", (path, englishValue) =>
        {
            var existing = targetRoot is null ? null : TryGetString(targetRoot, path);
            rows.Add(new TranslationRow(path, englishValue, existing ?? string.Empty, existedInTarget: existing is not null));
        });
        return rows;
    }

    /// <summary>
    /// Hedef dosyanın (varsa) KENDİ anahtar sırasını birebir korur — repolarda gördüğümüz gibi
    /// tr.json/mne.json bazı objelerde en.json'dan farklı sırada olabiliyor; İngilizce'den
    /// baştan inşa etmek bu durumda her kaydette anlamsız, devasa bir sıralama diff'ine yol
    /// açardı. Yalnız İngilizce'de olup hedefte henüz olmayan anahtarlar İngilizce'nin
    /// sırasıyla objenin sonuna eklenir (yeni özellik gelince dosyaya elle böyle eklenir).
    /// Diziler (array) index'le sıralı olduğundan İngilizce yapısından üretilir — sıralama
    /// sorunu yalnız obje anahtarlarında olur.
    /// </summary>
    public static string BuildOutputJson(JsonNode englishRoot, JsonNode? targetRoot, IReadOnlyList<TranslationRow> rows)
    {
        var values = rows.ToDictionary(r => r.KeyPath, r => r.TargetValue);
        var merged = Merge(englishRoot, targetRoot, "", values);

        var sb = new StringBuilder();
        WriteNode(sb, merged, 0);
        sb.Append('\n');
        return sb.ToString();
    }

    private static JsonNode Merge(JsonNode? englishNode, JsonNode? targetNode, string path, IReadOnlyDictionary<string, string> values)
    {
        switch (englishNode)
        {
            case JsonObject englishObj:
            {
                var result = new JsonObject();
                if (targetNode is JsonObject targetObj)
                {
                    foreach (var key in targetObj.Select(kv => kv.Key).ToList())
                    {
                        var childPath = path.Length == 0 ? key : $"{path}.{key}";
                        result[key] = englishObj.ContainsKey(key)
                            ? Merge(englishObj[key], targetObj[key], childPath, values)
                            : targetObj[key]?.DeepClone();
                    }
                }
                foreach (var key in englishObj.Select(kv => kv.Key).ToList())
                {
                    if (result.ContainsKey(key)) continue;
                    var childPath = path.Length == 0 ? key : $"{path}.{key}";
                    result[key] = Merge(englishObj[key], null, childPath, values);
                }
                return result;
            }
            case JsonArray englishArr:
            {
                var result = new JsonArray();
                var targetArr = targetNode as JsonArray;
                for (var i = 0; i < englishArr.Count; i++)
                {
                    var childPath = $"{path}[{i}]";
                    var targetChild = targetArr is not null && i < targetArr.Count ? targetArr[i] : null;
                    result.Add(Merge(englishArr[i], targetChild, childPath, values));
                }
                return result;
            }
            case JsonValue englishVal when englishVal.TryGetValue(out string? _):
                return JsonValue.Create(values.TryGetValue(path, out var v) ? v : string.Empty)!;
            case JsonValue englishVal:
                return englishVal.DeepClone();
            default:
                return JsonValue.Create((string?)null)!;
        }
    }

    private static void WriteNode(StringBuilder sb, JsonNode? node, int indent)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj.Count == 0) { sb.Append("{}"); break; }
                // NOT: objeleri (dizilerin aksine) uzunluğa göre tek satıra indirmiyoruz —
                // kaynak dosyalarda bazı objeler elle tek satır yazılmış, bazıları elle çok
                // satıra bölünmüş (Prettier bunu KORUR, uzunluğa göre karar vermez); hangisinin
                // hangi olduğunu orijinal metin düzeni olmadan bilemeyiz. Objeleri her zaman çok
                // satırlı yazmak, nadir görülen "elle tek satır yazılmış küçük obje" durumunda
                // kaydettiğinde o objenin çok satıra açılması dışında hiçbir fark yaratmaz.
                sb.Append("{\n");
                var keys = obj.Select(kv => kv.Key).ToList();
                for (var i = 0; i < keys.Count; i++)
                {
                    sb.Append(' ', indent + 4);
                    WriteJsonString(sb, keys[i]);
                    sb.Append(": ");
                    WriteNode(sb, obj[keys[i]], indent + 4);
                    if (i < keys.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', indent).Append('}');
                break;

            case JsonArray arr:
                if (arr.Count == 0) { sb.Append("[]"); break; }
                var allPrimitive = arr.All(e => e is null or JsonValue);
                var inline = new StringBuilder();
                if (allPrimitive)
                {
                    inline.Append('[');
                    for (var i = 0; i < arr.Count; i++)
                    {
                        WritePrimitive(inline, arr[i]);
                        if (i < arr.Count - 1) inline.Append(", ");
                    }
                    inline.Append(']');
                }
                // Kısa primitif diziler ("levels": ["Zayıf", ...]) tek satırda; uzun olanlar
                // (uzun cümle listeleri gibi) okunabilirlik için satır başına bir öğe olacak
                // şekilde yazılır — repodaki dosyaların mevcut karışık biçimine en yakın yaklaşım.
                if (allPrimitive && indent + inline.Length <= 100)
                {
                    sb.Append(inline);
                }
                else if (allPrimitive)
                {
                    sb.Append("[\n");
                    for (var i = 0; i < arr.Count; i++)
                    {
                        sb.Append(' ', indent + 4);
                        WritePrimitive(sb, arr[i]);
                        if (i < arr.Count - 1) sb.Append(',');
                        sb.Append('\n');
                    }
                    sb.Append(' ', indent).Append(']');
                }
                else
                {
                    sb.Append("[\n");
                    for (var i = 0; i < arr.Count; i++)
                    {
                        sb.Append(' ', indent + 4);
                        WriteNode(sb, arr[i], indent + 4);
                        if (i < arr.Count - 1) sb.Append(',');
                        sb.Append('\n');
                    }
                    sb.Append(' ', indent).Append(']');
                }
                break;

            default:
                WritePrimitive(sb, node);
                break;
        }
    }

    private static void WritePrimitive(StringBuilder sb, JsonNode? node)
    {
        if (node is null) { sb.Append("null"); return; }
        if (node is JsonValue val && val.TryGetValue(out string? s)) { WriteJsonString(sb, s); return; }
        sb.Append(node!.ToJsonString());
    }

    /// <summary>
    /// JSON string kaçışlaması: yalnız " \ ve kontrol karakterlerini kaçışlar; ASCII-dışı
    /// karakterleri (Türkçe, emoji, diğer diller) orijinal dosyalardaki gibi düz bırakır.
    /// </summary>
    private static void WriteJsonString(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (var c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }

    private static void Walk(JsonNode? node, string path, Action<string, string> onLeafString)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (key, value) in obj)
                {
                    var childPath = path.Length == 0 ? key : $"{path}.{key}";
                    Walk(value, childPath, onLeafString);
                }
                break;
            case JsonArray arr:
                for (var i = 0; i < arr.Count; i++)
                {
                    Walk(arr[i], $"{path}[{i}]", onLeafString);
                }
                break;
            case JsonValue val:
                if (val.TryGetValue(out string? s))
                    onLeafString(path, s);
                break;
        }
    }

    /// <summary>Nokta/köşeli-parantez yolunu (ör. "home.steps[0].title") ağaçta gezip string değer döndürür.</summary>
    private static string? TryGetString(JsonNode root, string path)
    {
        JsonNode? cur = root;
        var i = 0;
        while (i < path.Length && cur is not null)
        {
            if (path[i] == '[')
            {
                var end = path.IndexOf(']', i);
                if (end < 0) return null;
                var idx = int.Parse(path.Substring(i + 1, end - i - 1));
                cur = cur is JsonArray arr && idx < arr.Count ? arr[idx] : null;
                i = end + 1;
            }
            else
            {
                var start = i;
                while (i < path.Length && path[i] != '.' && path[i] != '[') i++;
                var key = path.Substring(start, i - start);
                cur = cur is JsonObject obj && obj.TryGetPropertyValue(key, out var v) ? v : null;
            }
            if (i < path.Length && path[i] == '.') i++;
        }

        return cur is JsonValue jv && jv.TryGetValue(out string? s) ? s : null;
    }
}
