// General language detector for auto-switch (hybrid design, Manh
// 2026-12-12 — mac doc TTS_WORD_SYNC_HIGHLIGHT.md §7): classify a
// word among a candidate set (languages with voices + the formula
// set), never open-set guessing. Evidence, strongest first: writing
// script (Han, kana, Cyrillic, Arabic...), Vietnamese tone marks,
// diacritic signatures, then common-word lists for Latin languages.
// The detector only returns a language code; which voice (local or
// cloud) speaks it is the voice layer's job.

namespace TransPeek.Core.ContinuousListen;

public static class LanguageDetector
{
    // Vietnamese tone-marked letters — unique to Vietnamese. The base
    // letters ă/â/ê/ô are shared with French/Romanian, so they go
    // through the signature table instead of deciding alone.
    private const string VietnameseToneLetters =
        "ơưđàáảãạằắẳẵặầấẩẫậèéẻẽẹềếểễệìíỉĩịòóỏõọồốổỗộờớởỡợùúủũụừứửữựỳýỷỹỵƠƯĐÀÁẢÃẠẰẮẲẴẶẦẤẨẪẬÈÉẺẼẸỀẾỂỄỆÌÍỈĨỊÒÓỎÕỌỒỐỔỖỘỜỚỞỠỢÙÚỦŨỤỪỨỬỮỰỲÝỶỸỴ";

    // Diacritic signature: a letter and the languages that use it.
    // Decides only when exactly one of them is a candidate.
    private static readonly Dictionary<char, string[]> Signatures = new()
    {
        ['ñ'] = ["es"], ['ã'] = ["pt"], ['õ'] = ["pt", "et"], ['ß'] = ["de"],
        ['ğ'] = ["tr"], ['ş'] = ["tr"], ['ı'] = ["tr", "az"], ['ə'] = ["az"],
        ['ł'] = ["pl"], ['ż'] = ["pl"], ['ź'] = ["pl"], ['ń'] = ["pl"],
        ['ř'] = ["cs"], ['ě'] = ["cs"], ['ů'] = ["cs"],
        ['ő'] = ["hu"], ['ű'] = ["hu"],
        ['æ'] = ["da", "no"], ['ø'] = ["da", "no"],
        ['å'] = ["sv", "da", "no", "fi"],
        ['ä'] = ["de", "sv", "fi", "et"], ['ö'] = ["de", "sv", "fi", "tr", "hu", "et"],
        ['ü'] = ["de", "tr", "es", "et", "hu"],
        ['é'] = ["fr", "es", "it", "pt", "ca"], ['è'] = ["fr", "it", "ca"],
        ['à'] = ["fr", "it", "pt", "ca"], ['ç'] = ["fr", "pt", "tr", "ca"],
        ['â'] = ["vi", "fr", "ro", "pt"], ['ê'] = ["vi", "fr", "pt"],
        ['ô'] = ["vi", "fr", "pt", "sk"], ['î'] = ["fr", "ro", "it"],
        ['ï'] = ["fr", "nl"], ['ë'] = ["fr", "nl"], ['ù'] = ["fr", "it"],
        ['ò'] = ["it", "ca"], ['ì'] = ["it"],
        ['á'] = ["es", "pt", "hu", "cs", "sk", "is"], ['í'] = ["es", "pt", "cs", "sk", "is"],
        ['ó'] = ["es", "pt", "pl", "hu", "cs", "sk", "is"], ['ú'] = ["es", "pt", "cs", "sk", "is"],
        ['ý'] = ["cs", "sk", "is"],
        ['č'] = ["cs", "sk", "sl", "hr", "lv"], ['š'] = ["cs", "sk", "sl", "hr", "lv", "fi"],
        ['ž'] = ["cs", "sk", "sl", "hr", "lv"],
        ['ć'] = ["hr", "bs", "pl"], ['ą'] = ["pl", "lt"], ['ę'] = ["pl", "lt"],
        ['ș'] = ["ro"], ['ț'] = ["ro"], ['ă'] = ["ro", "vi"],
    };

    // Distinctive letters inside a shared script.
    private static readonly Dictionary<char, string> DistinctiveLetters = new()
    {
        ['і'] = "uk", ['ї'] = "uk", ['є'] = "uk", ['ґ'] = "uk",
        ['І'] = "uk", ['Ї'] = "uk", ['Є'] = "uk", ['Ґ'] = "uk",
        ['ђ'] = "sr", ['ћ'] = "sr", ['џ'] = "sr",
        ['ѓ'] = "mk", ['ќ'] = "mk",
        ['پ'] = "fa", ['چ'] = "fa", ['گ'] = "fa", ['ژ'] = "fa",
        ['ھ'] = "ur", ['ے'] = "ur", ['ڑ'] = "ur",
        ['ळ'] = "mr",
    };

    // Classify one word among the candidates (null = every language
    // the detector knows). Weak = a short common word (3 letters or
    // fewer) — counts only in a run or next to a strong word of the
    // same language (short-word rule). Null = no confident evidence.
    public static (string Language, bool Weak)? ClassifyWord(
        string word, IReadOnlyCollection<string>? candidates)
    {
        var stripped = word.Trim()
            .TrimStart('\'', '"', '(', '[', '{', '«', '“')
            .TrimEnd('\'', '"', ')', ']', '}', '.', ',', ';', ':', '!', '?', '»', '”');
        if (stripped.Length == 0 || stripped.All(char.IsDigit))
            return null;

        bool IsCandidate(string lang) => candidates is null || candidates.Contains(lang);

        // Script evidence: kana anywhere means Japanese (kanji alone
        // would look Chinese); otherwise the first distinctive
        // script in the word decides its language family.
        string[]? scriptLanguages = null;
        foreach (var c in stripped)
        {
            if (DistinctiveLetters.TryGetValue(c, out var distinctive) && IsCandidate(distinctive))
                return (distinctive, false);
            var family = ScriptFamily(c);
            if (family is null)
                continue;
            if (family[0] == "ja")
                return IsCandidate("ja") ? ("ja", false) : null;
            scriptLanguages ??= family;
        }
        if (scriptLanguages is not null)
        {
            foreach (var lang in scriptLanguages)
            {
                if (IsCandidate(lang))
                    return (lang, false);
            }
            return null;
        }

        // Vietnamese tone marks are unique to Vietnamese.
        if (IsCandidate("vi") && stripped.Any(c => VietnameseToneLetters.Contains(c)))
            return ("vi", false);

        // Diacritic signature: one candidate remaining decides
        // strongly; several remaining is weak evidence for the
        // first (priority order) — it counts only next to a strong
        // word of that language, so "trên" (ê) follows Vietnamese
        // neighbours and "être" follows French ones.
        List<string>? signature = null;
        foreach (var c in stripped)
        {
            if (Signatures.TryGetValue(char.ToLowerInvariant(c), out var langs))
            {
                signature ??= [];
                foreach (var lang in langs.Where(IsCandidate))
                {
                    if (!signature.Contains(lang))
                        signature.Add(lang);
                }
            }
        }
        if (signature is { Count: 1 })
            return (signature[0], false);
        if (signature is { Count: > 1 }
            && !CommonWords.Any(pair => IsCandidate(pair.Key) && pair.Value.Contains(stripped)))
            return (signature[0], true);

        // Common-word lists: exactly one candidate list containing
        // the word decides (weak when short). Several lists (shared
        // words like "in"/"a"/"die" — common once the candidate set
        // grows from installed voices) is weak evidence for the
        // first by priority, English first: it counts only in a run
        // or next to a strong word, so English runs still switch
        // while a lone shared word inside another language inherits.
        string? match = null;
        var shared = false;
        foreach (var (lang, words) in CommonWords)
        {
            if (!IsCandidate(lang) || !words.Contains(stripped))
                continue;
            if (match is null || lang == "en")
                match = lang;
            else
                shared = true;
            if (lang == "en" && match != "en")
                shared = true;
        }
        if (match is not null)
            return (match, shared || stripped.Length <= 3);

        // Unknown plain-ASCII word: weak English evidence when
        // English is a candidate and the word is not undiacritized
        // Vietnamese. Company log #394: "stay focused and trust the
        // process" was read with the Vietnamese voice because none
        // of those words are in the common list. Weak means a lone
        // loanword ("team") still inherits; a run switches.
        if (IsCandidate("en") && stripped.Length >= 3
            && stripped.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '\'')
            && !UndiacritizedVietnamese.Contains(stripped))
            return ("en", true);
        return null;
    }

    // Per-word evidence scores for every candidate (sequence-scored
    // auto-switch, Manh approved trial 2026-12-12): overlap is NOT
    // collapsed to one winner — "in" scores for en/de/nl alike and
    // the segmenter's whole-sequence path decides. Neutral tokens
    // (numbers, URLs, code-like) score zero everywhere.
    public static Dictionary<string, double> ScoreWord(
        string word, IReadOnlyCollection<string> candidates, bool sentenceStart = false)
    {
        var scores = new Dictionary<string, double>();
        void Add(string lang, double value)
        {
            if (candidates.Contains(lang))
                scores[lang] = scores.GetValueOrDefault(lang) + value;
        }
        var stripped = word.Trim()
            .TrimStart('\'', '"', '(', '[', '{', '«', '“')
            .TrimEnd('\'', '"', ')', ']', '}', '.', ',', ';', ':', '!', '?', '»', '”');
        if (stripped.Length == 0 || stripped.All(char.IsDigit)
            || stripped.Contains("://") || stripped.Contains('@'))
            return scores;

        // Script evidence: kana means Japanese; a distinctive letter
        // decides inside a shared script; otherwise the whole script
        // family scores (the path picks among its members).
        string[]? scriptLanguages = null;
        foreach (var c in stripped)
        {
            if (DistinctiveLetters.TryGetValue(c, out var distinctive))
                Add(distinctive, 8);
            var family = ScriptFamily(c);
            if (family is null)
                continue;
            if (family[0] == "ja")
            {
                Add("ja", 8);
                return scores;
            }
            scriptLanguages ??= family;
        }
        if (scriptLanguages is not null)
        {
            foreach (var lang in scriptLanguages)
                Add(lang, 8);
            return scores;
        }

        // Vietnamese tone marks are unique to Vietnamese.
        if (stripped.Any(c => VietnameseToneLetters.Contains(c)))
            Add("vi", 8);

        // Diacritic signatures score every language using the letter.
        foreach (var c in stripped)
        {
            if (Signatures.TryGetValue(char.ToLowerInvariant(c), out var langs))
            {
                var present = langs.Where(candidates.Contains).ToList();
                foreach (var lang in present)
                    Add(lang, present.Count == 1 ? 6 : 2.5);
            }
        }

        // Dictionary membership: longer words are stronger evidence;
        // a shared short function word scores weakly for all its
        // languages. A capitalised sentence-start word is discounted
        // (it may be a name — neighbours decide, not the capital).
        var inDictionary = false;
        foreach (var (lang, words) in CommonWords)
        {
            if (!words.Contains(stripped))
                continue;
            inDictionary = true;
            var value = stripped.Length <= 2 ? 1.2 : stripped.Length == 3 ? 2.2 : stripped.Length == 4 ? 3 : 4.5;
            // English suffix evidence is not discounted ("Honestly,").
            var englishSuffix = lang == "en" && HasEnglishSuffix(stripped);
            if (sentenceStart && char.IsUpper(stripped[0]) && !englishSuffix)
                value *= 0.6;
            Add(lang, value);
        }
        // Undiacritized Vietnamese scores only when the word is not
        // also common English ("the" is Vietnamese "thế" without
        // marks, but in mixed text it is English far more often —
        // it blocked "the cat" from switching, CI #397/#398).
        if (UndiacritizedVietnamese.Contains(stripped)
            && !CommonWords["en"].Contains(stripped))
            Add("vi", 2.5);

        // Unknown plain-ASCII word: weak English, stronger with
        // letters Vietnamese lacks (f/j/w/z) or English suffixes.
        if (!inDictionary && stripped.Length >= 3
            && stripped.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '\'')
            && !UndiacritizedVietnamese.Contains(stripped))
        {
            // Long unknown ASCII words are technical English far
            // more often than Vietnamese (log #399: "timeline",
            // "overthinking", "process" were skipped); the
            // sentence-start capital discount applies to the base
            // only, not to suffix evidence ("Honestly,").
            var value = stripped.Length >= 7 ? 3.4 : 1.6;
            if (sentenceStart && char.IsUpper(stripped[0]))
                value *= 0.6;
            var lower = stripped.ToLowerInvariant();
            if (lower.Any(c => c is 'f' or 'j' or 'w' or 'z'))
                value += 1;
            var suffix = HasEnglishSuffix(lower);
            if (suffix)
                value += 2;
            // A capitalised unknown word without an English suffix
            // is probably a name — cap its evidence so neighbours
            // decide ("Xyzabc xin chào..." stays Vietnamese).
            if (char.IsUpper(stripped[0]) && !suffix)
                value = Math.Min(value, 1.0);
            Add("en", value);
        }
        return scores;
    }

    // English suffix evidence for auto-switch scoring.
    private static bool HasEnglishSuffix(string word)
    {
        var lower = word.ToLowerInvariant();
        return lower.EndsWith("ing") || lower.EndsWith("ed")
            || lower.EndsWith("tion") || lower.EndsWith("ly")
            || lower.EndsWith("ness") || lower.EndsWith("ment");
    }

    // The dominant language of a text among the candidates, by
    // strong-word count; null when nothing classifies. Used as the
    // default voice when the source language is Auto.
    public static string? DetectDominant(string? text, IReadOnlyCollection<string>? candidates)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var counts = new Dictionary<string, int>();
        foreach (var word in text.Split(
            [' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (ClassifyWord(word, candidates) is { Weak: false } hit)
                counts[hit.Language] = counts.GetValueOrDefault(hit.Language) + 1;
        }
        return counts.Count == 0
            ? null
            : counts.MaxBy(pair => pair.Value).Key;
    }

    // The language family of a character's writing script, in
    // priority order; null for Latin and neutral characters.
    private static string[]? ScriptFamily(char c) => c switch
    {
        >= '\u3040' and <= '\u30FF' => ["ja"],
        >= '\u4E00' and <= '\u9FFF' => ["zh", "ja"],
        >= '\u3400' and <= '\u4DBF' => ["zh", "ja"],
        >= '\uAC00' and <= '\uD7AF' => ["ko"],
        >= '\u1100' and <= '\u11FF' => ["ko"],
        >= '\u0400' and <= '\u04FF' => ["ru", "uk", "bg", "sr", "mk", "be"],
        >= '\u0600' and <= '\u06FF' => ["ar", "fa", "ur", "ps"],
        >= '\u0750' and <= '\u077F' => ["ar", "fa", "ur", "ps"],
        >= '\u0590' and <= '\u05FF' => ["he"],
        >= '\u0E00' and <= '\u0E7F' => ["th"],
        >= '\u0900' and <= '\u097F' => ["hi", "mr", "ne"],
        >= '\u0370' and <= '\u03FF' => ["el"],
        >= '\u0530' and <= '\u058F' => ["hy"],
        >= '\u10A0' and <= '\u10FF' => ["ka"],
        >= '\u0980' and <= '\u09FF' => ["bn"],
        >= '\u0B80' and <= '\u0BFF' => ["ta"],
        >= '\u0C00' and <= '\u0C7F' => ["te"],
        >= '\u0C80' and <= '\u0CFF' => ["kn"],
        >= '\u0D00' and <= '\u0D7F' => ["ml"],
        >= '\u0A80' and <= '\u0AFF' => ["gu"],
        >= '\u0A00' and <= '\u0A7F' => ["pa"],
        >= '\u0E80' and <= '\u0EFF' => ["lo"],
        >= '\u1780' and <= '\u17FF' => ["km"],
        >= '\u1000' and <= '\u109F' => ["my"],
        >= '\u1200' and <= '\u137F' => ["am"],
        >= '\u0D80' and <= '\u0DFF' => ["si"],
        _ => null,
    };

    // Common words per Latin-script language (function words first —
    // they carry the language signal). A word shared by several
    // candidate lists is ambiguous and decides nothing, so overlap
    // between lists is safe and expected.
    private static readonly Dictionary<string, HashSet<string>> CommonWords = new()
    {
        ["en"] = Words("the be to of and a in that it was for on are as with his they i at this have from or one had by but not what all were we when your can said there use an each which she do how their if will up other about out many then them these so some her would make like him into time has look two more go see no way could people my than first water been call who its now find long down day did get come made may part over new sound take only little work know place year live me back give most very after thing our just name good man think say great where help through much before line right too mean old any same tell follow came want show also around form three small set put end does another well large must big even such because turn here why ask went men read need land different home us move try kind hand again change off play air away house point page letter mother answer found study still learn should world high every near add food between own below country plant last school father keep tree never start city earth eye light thought head under story saw left few while along might close something seem next hard open example begin life always those both paper together got group often run hello yes please thanks thank you he is am today yesterday tomorrow morning night week month woman child children friend book car room door window table chair money love cat mat dog sleep sleeps use using used click file data text screen app user settings update version download install close save copy paste search check hide enable disable option options button menu language voice reading translate translation word words sentence paragraph page pages site web online free pro premium account login sign password email message messages notification notifications keyboard mouse sound audio video image images photo photos document documents folder folders list view views home back next previous start stop pause resume play playing speak speaking listen listening fast slow speed rate level levels mode modes light dark theme color colors size sizes font fonts honestly basically actually test testing timeline deadline"),
        ["fr"] = Words("le la les de des du un une et est dans que qui pour pas sur plus par au aux ce il ne se son avec être ont je tu nous vous ils elle mais ou comme tout aussi faire peut même si bien où quand très sans sous entre chez depuis pendant avant après contre vers merci bonjour oui non homme femme enfant jour nuit temps maison monde vie main yeux heure chose personne pays moment question travail gouvernement exemple famille corps problème place mois lot semaine porte air eau terre feu ami livre ville histoire exemple merci beaucoup toujours jamais souvent ici là alors donc car puisque cependant"),
        ["de"] = Words("der die das und ist ein eine einen einem einer eines den dem des in im am an auf für mit von zu zur zum nicht sich es auch als nach bei um aus über vor durch gegen ohne zwischen aber oder wenn weil dass da so wie noch nur schon sehr mehr man ich du er sie wir ihr mein dein sein ihr unser euer haben sein werden können müssen wollen sollen dürfen mögen machen gehen kommen sehen wissen geben nehmen finden denken sagen sprechen heute morgen gestern danke bitte ja nein mann frau kind tag nacht zeit haus welt leben hand auge stunde ding person land moment frage arbeit beispiel familie körper problem platz monat woche tür luft wasser erde feuer freund buch stadt geschichte immer nie oft hier dort dann also denn"),
        ["es"] = Words("el la los las de un una unos unas y en es que los del se las por un para con no una su al lo como más pero sus le ya o este sí porque esta entre cuando muy sin sobre también me hasta hay donde quien desde todo nos durante uno ni contra otros ese eso ante ellos esto mí antes algunos qué unos yo otro otras otra él tanto esa estos mucho quienes nada muchos cual poco ella estar estas algunas algo nosotros mi mis tú te ti tu tus ellas nosotras vosotros gracias hola hombre mujer niño día noche tiempo casa mundo vida mano ojos hora cosa persona país momento pregunta trabajo gobierno ejemplo familia cuerpo problema lugar mes semana puerta aire agua tierra fuego amigo libro ciudad historia siempre nunca menudo aquí allí entonces"),
        ["it"] = Words("il lo la i gli le di un una uno che e è in con per non si più anche come ma se ne questo quello io tu lui lei noi voi loro mio tuo suo nostro vostro essere avere fare dire potere volere sapere stare vedere andare venire dare prendere trovare pensare sentire parlare oggi domani ieri grazie prego sì uomo donna bambino giorno notte tempo casa mondo vita mano occhi ora cosa persona paese momento domanda lavoro governo esempio famiglia corpo problema posto mese settimana porta aria acqua terra fuoco amico libro città storia sempre mai spesso qui là allora quindi perché quando dove chi cosa come quanto molto poco bene male nuovo grande piccolo primo ultimo altro stesso"),
        ["pt"] = Words("o a os as de um uma uns umas e em é que do da dos das por pelo pela pelos pelas para com não se na no nas nos ao à aos às eu tu ele ela nós vós eles elas meu minha seu sua nosso nossa este esta esse essa aquele aquela isto isso aquilo ser estar ter haver fazer dizer poder querer saber ver ir vir dar tomar encontrar pensar sentir falar hoje amanhã ontem obrigado obrigada por favor sim homem mulher criança dia noite tempo casa mundo vida mão olhos hora coisa pessoa país momento pergunta trabalho governo exemplo família corpo problema lugar mês semana porta ar água terra fogo amigo livro cidade história sempre nunca muitas vezes aqui ali então porque quando onde quem"),
        ["nl"] = Words("de het een van ik te dat die in een hij het niet zijn is op aan met als voor had er maar om hem door over ze uit der aan bij nog zal mij aan dit deze aan wie wordt ons naar toe aan hun haar dit deze deze deze deze aan wie wordt ons naar toe aan hun haar dit deze deze dank je wel ja nee man vrouw kind dag nacht tijd huis wereld leven hand ogen uur ding persoon land moment vraag werk regering voorbeeld familie lichaam probleem plaats maand week deur lucht water aarde vuur vriend boek stad geschiedenis altijd nooit vaak hier daar dan dus omdat wanneer waar wie wat hoe hoeveel veel weinig goed slecht nieuw groot klein eerste laatste ander zelfde"),
        ["id"] = Words("yang dan di ke dari ini itu untuk dengan tidak ada akan pada saya anda dia kami kita mereka adalah juga atau tetapi karena jika ketika sudah telah dapat harus bisa lebih sangat hanya saja masih lagi seperti tentang antara setelah sebelum sejak sampai hingga oleh bagi para seorang sebuah terima kasih halo ya tidak laki perempuan anak hari malam waktu rumah dunia hidup tangan mata jam hal orang negara saat pertanyaan pekerjaan pemerintah contoh keluarga tubuh masalah tempat bulan minggu pintu udara air tanah api teman buku kota sejarah selalu tidak pernah sering di sini di sana lalu jadi karena kapan di mana siapa apa bagaimana berapa banyak sedikit baik buruk baru besar kecil pertama terakhir lain sama"),
        ["ms"] = Words("yang dan di ke dari ini itu untuk dengan tidak ada akan pada saya anda dia kami kita mereka adalah juga atau tetapi kerana jika apabila sudah telah dapat harus boleh lebih sangat hanya sahaja masih lagi seperti tentang antara selepas sebelum sejak sampai hingga oleh bagi para seorang sebuah terima kasih halo ya tidak lelaki perempuan anak hari malam masa rumah dunia hidup tangan mata jam perkara orang negara saat soalan pekerjaan kerajaan contoh keluarga badan masalah tempat bulan minggu pintu udara air tanah api kawan buku bandar sejarah selalu tidak pernah kerap di sini di sana lalu jadi kerana bila di mana siapa apa bagaimana berapa banyak sedikit baik buruk baru besar kecil pertama terakhir lain sama"),
        ["tr"] = Words("bir ve bu da de ne çok için gibi daha en hiç kadar sonra önce arasında üzerinde altında içinde dışında yanında karşısında doğru göre rağmen dolayı ötürü beri beri teşekkür merhaba evet hayır adam kadın çocuk gün gece zaman ev dünya hayat el göz saat şey kişi ülke an soru iş hükümet örnek aile vücut sorun yer ay hafta kapı hava su toprak ateş arkadaş kitap şehir tarih her zaman asla sık sık burada orada sonra yani çünkü ne zaman nerede kim ne nasıl ne kadar çok az iyi kötü yeni büyük küçük ilk son başka aynı ben sen o biz siz onlar benim senin onun bizim sizin onların olmak etmek yapmak demek bilmek görmek gitmek gelmek vermek almak bulmak düşünmek"),
        ["pl"] = Words("i w z na nie to się że do tak jak ale po co już jeszcze tylko bardzo też może być mieć robić mówić wiedzieć widzieć iść przyjść dać wziąć znaleźć myśleć czuć rozmawiać dzisiaj jutro wczoraj dziękuję proszę tak nie mężczyzna kobieta dziecko dzień noc czas dom świat życie ręka oczy godzina rzecz osoba kraj moment pytanie praca rząd przykład rodzina ciało problem miejsce miesiąc tydzień drzwi powietrze woda ziemia ogień przyjaciel książka miasto historia zawsze nigdy często tutaj tam wtedy więc ponieważ kiedy gdzie kto co jak ile dużo mało dobrze źle nowy duży mały pierwszy ostatni inny ten sam ja ty on ona my wy oni one mój twój jego jej nasz wasz ich"),
        ["cs"] = Words("a v z na se že do tak jak ale po co už ještě jen velmi také může být mít dělat říkat vědět vidět jít přijít dát vzít najít myslet cítit mluvit dnes zítra včera děkuji prosím ano ne muž žena dítě den noc čas dům svět život ruka oči hodina věc osoba země moment otázka práce vláda příklad rodina tělo problém místo měsíc týden dveře vzduch voda země oheň přítel kniha město historie vždy nikdy často tady tam pak tedy protože kdy kde kdo co jak kolik mnoho málo dobře špatně nový velký malý první poslední jiný stejný já ty on ona my vy oni můj tvůj jeho její náš váš jejich"),
        ["sv"] = Words("och det att i en jag hon som han på den med var sig för så till är men ett om hade de av icke mig du henne då sin nu har inte hans hennes där min man ej vid kunde skulle från ut när efter upp vi dem vara vad över än dig kan sina här ha mot alla under någon eller allt mycket sedan ju denna själv detta åt utan varit hur ingen mitt ni blev bli samma vilken er sådan vår blivit dess inom mellan sådant varför varje vilka ditt vem vilket sitta sådan tack hej ja nej man kvinna barn dag natt tid hus värld liv hand ögon timme sak person land ögonblick fråga arbete regering exempel familj kropp problem plats månad vecka dörr luft vatten jord eld vän bok stad historia alltid aldrig ofta här där då alltså eftersom när var vem vad hur hur mycket"),
        ["da"] = Words("og det at i en jeg hun som han på den med var sig for så til er men et om havde de af ikke mig du hende da sin nu har ikke hans hendes der min man ej ved kunne skulle fra ud når efter op vi dem være hvad over end dig kan sine her have mod alle under nogen eller alt meget siden jo denne selv dette åt uden været hvordan ingen mit ni blev blive samme hvilken jer sådan vores blevet dets inden mellem sådant hvorfor hver hvilke dit hvem hvilket sidde sådan tak hej ja nej mand kvinde barn dag nat tid hus verden liv hånd øjne time ting person land øjeblik spørgsmål arbejde regering eksempel familie krop problem sted måned uge dør luft vand jord ild ven bog by historie altid aldrig ofte her der så altså fordi hvornår hvor hvem hvad hvordan hvor meget"),
        ["no"] = Words("og det at i en jeg hun som han på den med var seg for så til er men et om hadde de av ikke meg du henne da sin nå har ikke hans hennes der min mann ei ved kunne skulle fra ut når etter opp vi dem være hva over enn deg kan sine her ha mot alle under noen eller alt mye siden jo denne selv dette åt uten vært hvordan ingen mitt dere ble bli samme hvilken dere slik vår blitt dets innen mellom sånt hvorfor hver hvilke ditt hvem hvilket sitte slik takk hei ja nei mann kvinne barn dag natt tid hus verden liv hånd øyne time ting person land øyeblikk spørsmål arbeid regjering eksempel familie kropp problem sted måned uke dør luft vann jord ild venn bok by historie alltid aldri ofte her der så altså fordi når hvor hvem hva hvordan hvor mye"),
        ["fi"] = Words("ja se että ei kun niin kuin mutta ovat oli on en et emme ette eivät minä sinä hän me te he tämä tuo nämä nuo mikä kuka missä milloin miten miksi kuinka paljon vähän hyvin huonosti uusi suuri pieni ensimmäinen viimeinen toinen sama kiitos hei kyllä mies nainen lapsi päivä yö aika talo maailma elämä käsi silmät tunti asia henkilö maa hetki kysymys työ hallitus esimerkki perhe keho ongelma paikka kuukausi viikko ovi ilma vesi maa tuli ystävä kirja kaupunki historia aina ei koskaan usein täällä siellä sitten siis koska olla tehdä sanoa tietää nähdä mennä tulla antaa ottaa löytää ajatella tuntea puhua tänään huomenna eilen"),
        ["ro"] = Words("și cel care în un o pe că nu este sunt fost fi avea face spune ști vedea merge veni da lua găsi gândi simți vorbi astăzi mâine ieri mulțumesc vă rog da bărbat femeie copil zi noapte timp casă lume viață mână ochi oră lucru persoană țară moment întrebare muncă guvern exemplu familie corp problemă loc lună săptămână ușă aer apă pământ foc prieten carte oraș istorie întotdeauna niciodată adesea aici acolo apoi deci pentru că când unde cine ce cum cât mult puțin bine rău nou mare mic primul ultimul altul același eu tu el ea noi voi ei ele meu tău său nostru vostru lor"),
        ["hu"] = Words("a az és hogy nem van volt lesz lenni csinálni mondani tudni látni menni jönni adni venni találni gondolni érezni beszélni ma holnap tegnap köszönöm kérem igen férfi nő gyermek nap éjszaka idő ház világ élet kéz szem óra dolog személy ország pillanat kérdés munka kormány példa család test probléma hely hónap hét ajtó levegő víz föld tűz barát könyv város történelem mindig soha gyakran itt ott aztán tehát mert mikor hol ki mi hogyan mennyi sok kevés jól rosszul új nagy kicsi első utolsó másik ugyanaz én te ő mi ti ők enyém tiéd övé miénk tiétek övék"),
    };

    // Common Vietnamese words written without diacritics — never
    // weak-English evidence.
    private static readonly HashSet<string> UndiacritizedVietnamese = Words(
        "nhau xem nhanh nhieu nho nhan nhin quy quoc quang quanh quyet quyen trong khong duoc nguoi viec hom nay minh ban cung nhu theo tren duoi truoc sau khi thi ma cua cho voi den vao len xuong lam noi nghe doc viet hoc biet muon can phai nen hay rat qua nua roi dang chua van con moi cac nhung mot hai bon nam bay tam chin muoi xin chao cam on the nao gi dau sao vay nhe day kia ay nay do kia chung ta ho anh chi em ong ba co chu bac");

    // Build a case-insensitive word set from a space-separated list.
    private static HashSet<string> Words(string list) =>
        new(list.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            StringComparer.OrdinalIgnoreCase);
}
