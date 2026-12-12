using OkRegis.Core.Commands;
using OkRegis.Core.Languages;
using OkRegis.Core.Settings;
using OkRegis.Core.Speech;
using OkRegis.Core.Text;

namespace OkRegis.Tests;

/// <summary>Le mot d'appel « ok » / « hey » est OBLIGATOIRE avant le nom de l'assistant (plus de nom seul).</summary>
public class WakeWordTests
{
    private static readonly ObsSnapshot Snap = new(new[] { "LoL" }, "LoL", new[] { "AFK" }, new[] { "Spotify" });

    private static ParseResult Parse(Language language, string heard, string name = "régis")
    {
        var s = new AppSettings { Language = language, AssistantName = name };
        return new CommandParser(s).Parse(heard, Snap);
    }

    [Theory]
    [InlineData(Language.French, "régis mets lol")]
    [InlineData(Language.English, "regis switch to lol")]
    [InlineData(Language.Spanish, "regis cambia a lol")]
    public void Le_nom_seul_ne_declenche_rien(Language language, string heard)
        => Assert.Equal(ParseStatus.NoWakeWord, Parse(language, heard).Status);

    [Theory]
    [InlineData(Language.French, "ok régis mets lol")]
    [InlineData(Language.French, "hey régis mets lol")]
    [InlineData(Language.English, "ok regis switch to lol")]
    [InlineData(Language.English, "hey regis switch to lol")]
    [InlineData(Language.Spanish, "ok regis cambia a lol")]
    [InlineData(Language.Spanish, "hey regis cambia a lol")]
    [InlineData(Language.Spanish, "oye regis cambia a lol")]
    public void Avec_ok_ou_hey_ca_marche(Language language, string heard)
        => Assert.Equal(ParseStatus.Ok, Parse(language, heard).Status);

    [Fact]
    public void Oye_n_est_un_mot_d_appel_qu_en_espagnol()
    {
        Assert.Equal(ParseStatus.NoWakeWord, Parse(Language.French, "oye régis mets lol").Status);
        Assert.Equal(ParseStatus.NoWakeWord, Parse(Language.English, "oye regis switch to lol").Status);
    }

    [Fact]
    public void Un_mot_d_appel_sans_le_nom_ne_suffit_pas()
        => Assert.Equal(ParseStatus.NoWakeWord, Parse(Language.French, "ok mets lol").Status);

    [Fact]
    public void Le_resultat_dit_combien_de_mots_forment_l_appel()
    {
        Assert.Equal(2, Parse(Language.French, "ok régis mets lol").WakeSpan);
        Assert.Equal(3, Parse(Language.French, "hey r deux mets lol", "R2").WakeSpan); // « r deux » = 2 mots de nom
        Assert.Equal(0, Parse(Language.French, "régis mets lol").WakeSpan);
    }

    [Theory]
    [InlineData(Language.French, "régis", new[] { "ok", "hey" })]
    [InlineData(Language.English, "regis", new[] { "ok", "hey" })]
    [InlineData(Language.Spanish, "regis", new[] { "ok", "hey", "oye" })]
    public void La_grammaire_ne_contient_que_des_phrases_avec_mot_d_appel(Language language, string name, string[] wakes)
    {
        var pack = LanguagePack.For(language);
        var words = pack.FixedWords.Concat(new[] { name, "lol", "afk", "spotify" }).Concat(pack.Verbs.SelectMany(v => v.Phrase.Split(' '))).Distinct();
        var vocab = new Vocabulary(words, language);
        var settings = new AppSettings { Language = language, AssistantName = name };
        var result = GrammarBuilder.Build(settings, Snap, vocab);

        var phrases = result.Phrases.Where(p => p != "[unk]").ToList();
        Assert.NotEmpty(phrases);
        Assert.All(phrases, p => Assert.Contains(wakes, w => p.StartsWith(w + " " + name)));
        Assert.DoesNotContain(phrases, p => p.StartsWith(name + " "));
    }
}
