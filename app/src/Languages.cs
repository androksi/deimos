using System.Collections.Generic;
using System.Linq;

namespace Deimos
{
    public sealed class Language
    {
        public string Code, NameText;
        public string Name { get { return NameText; } }
        public override string ToString() { return NameText; }
    }

    public static class Languages
    {
        static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            {"af","Afrikaans"},{"ar","Arabic"},{"az","Azerbaijani"},{"be","Belarusian"},{"bg","Bulgarian"},{"bn","Bengali"},{"bs","Bosnian"},
            {"ca","Catalan"},{"cs","Czech"},{"da","Danish"},{"de","German"},{"el","Greek"},{"en","English"},{"es","Spanish"},{"et","Estonian"},
            {"eu","Basque"},{"fa","Persian"},{"fi","Finnish"},{"fr","French"},{"gl","Galician"},{"gu","Gujarati"},{"he","Hebrew"},{"hi","Hindi"},
            {"hr","Croatian"},{"hu","Hungarian"},{"id","Indonesian"},{"is","Icelandic"},{"it","Italian"},{"ja","Japanese"},{"kn","Kannada"},
            {"ko","Korean"},{"lt","Lithuanian"},{"lv","Latvian"},{"ml","Malayalam"},{"mr","Marathi"},{"ms","Malay"},{"mt","Maltese"},
            {"nb","Norwegian"},{"nl","Dutch"},{"pl","Polish"},{"pt","Portuguese"},{"ro","Romanian"},{"ru","Russian"},{"sk","Slovak"},
            {"sl","Slovenian"},{"sq","Albanian"},{"sr","Serbian"},{"sv","Swedish"},{"ta","Tamil"},{"te","Telugu"},{"th","Thai"},{"tl","Tagalog"},
            {"tr","Turkish"},{"ug","Uyghur"},{"uk","Ukrainian"},{"ur","Urdu"},{"vi","Vietnamese"},{"zh-Hans","Chinese (Simplified)"},{"zh-Hant","Chinese (Traditional)"}
        };

        // What the speech model understands.
        static readonly string[] Speech = "bg hr cs da nl en et fi fr de el hu it lv lt mt pl pt ro sk sl es sv ru uk".Split(' ');

        public static string Name(string code) { string n; return code != null && Names.TryGetValue(code, out n) ? n : code; }

        static List<Language> Make(IEnumerable<string> codes)
        {
            return codes.Select(c => new Language { Code = c, NameText = Name(c) }).OrderBy(l => l.NameText).ToList();
        }

        public static List<Language> Spoken { get { return Make(Speech); } }

        /// <summary>Every language a caption can be shown in.</summary>
        public static List<Language> Caption
        {
            get { return Make(Names.Keys.Where(c => c == "en" || Speech.Contains(c) || ModelStore.HasPair("en-" + c))); }
        }
    }
}
