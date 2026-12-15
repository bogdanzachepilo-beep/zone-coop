using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace ZoneCoop;

public static class GammaInfo
{
    public const string Repository = "https://github.com/Grokitach/Stalker_GAMMA";

    public static string? ReadVersion(string? gameDirectory)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory)) return null;
        foreach (var language in new[] { "eng", "rus" })
        {
            var path = Path.Combine(gameDirectory, "gamedata/configs/text", language, "_game_version.xml");
            if (!File.Exists(path)) continue;
            try
            {
                using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                var label = XDocument.Load(reader).Descendants("string").FirstOrDefault(node => (string?)node.Attribute("id") == "ui_st_game_version")?.Element("text")?.Value;
                var match = Regex.Match(label ?? "", @"G\.A\.M\.M\.A\.?\s+(\d+\.\d+\.\d+(?:\.\d+)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (match.Success) return match.Groups[1].Value;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException) { }
        }
        return null;
    }
}
