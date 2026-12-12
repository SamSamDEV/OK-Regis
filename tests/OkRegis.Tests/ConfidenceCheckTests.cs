using OkRegis.Core.Settings;
using OkRegis.Core.Speech;

namespace OkRegis.Tests;

/// <summary>Le mot d'appel et le nom doivent chacun dépasser le seuil (minimum) ; le reste de la phrase, en moyenne.</summary>
public class ConfidenceCheckTests
{
    private static Heard H(params (string Word, double Conf)[] words) =>
        new(string.Join(' ', words.Select(w => w.Word)), words.Average(w => w.Conf), words.Select(w => new HeardWord(w.Word, w.Conf)).ToList());

    [Fact]
    public void Tout_est_sur_donne_la_plus_petite_confiance_du_nom()
    {
        var v = ConfidenceCheck.Evaluate(H(("ok", 0.95), ("regis", 0.80), ("mets", 0.9), ("lol", 0.9)), wakeSpan: 2, min: 0.75);
        Assert.True(v.Accepted);
        Assert.Equal(0.80, v.Score, 3);   // le plus faible entre le nom (0,80) et la moyenne du reste (0,90)
    }

    [Fact]
    public void Un_seul_mot_du_nom_trop_faible_refuse_meme_si_la_moyenne_est_haute()
    {
        var v = ConfidenceCheck.Evaluate(H(("ok", 0.99), ("regis", 0.70), ("mets", 0.99), ("lol", 0.99)), 2, 0.75);
        Assert.False(v.Accepted);
        Assert.Equal(0.70, v.Score, 3);
    }

    [Fact]
    public void Le_mot_d_appel_aussi_doit_depasser_le_seuil()
    {
        var v = ConfidenceCheck.Evaluate(H(("ok", 0.60), ("regis", 0.95), ("mets", 0.95), ("lol", 0.95)), 2, 0.75);
        Assert.False(v.Accepted);
    }

    [Fact]
    public void Le_reste_de_la_phrase_est_juge_sur_sa_moyenne()
    {
        // un mot à 0,70 dans la commande ne suffit pas à refuser si la moyenne tient
        Assert.True(ConfidenceCheck.Evaluate(H(("ok", 0.9), ("regis", 0.9), ("mets", 0.70), ("lol", 0.95)), 2, 0.75).Accepted);
        // moyenne trop basse : refusé
        var low = ConfidenceCheck.Evaluate(H(("ok", 0.9), ("regis", 0.9), ("mets", 0.5), ("lol", 0.6)), 2, 0.75);
        Assert.False(low.Accepted);
        Assert.Equal(0.55, low.Score, 3);
    }

    [Fact]
    public void Un_nom_en_deux_mots_est_controle_mot_par_mot()
    {
        var v = ConfidenceCheck.Evaluate(H(("hey", 0.9), ("r", 0.9), ("deux", 0.6), ("mets", 0.9), ("lol", 0.9)), wakeSpan: 3, min: 0.75);
        Assert.False(v.Accepted);
    }

    [Fact]
    public void Un_mot_vosk_qui_donne_deux_mots_ne_decale_pas_le_nom()
    {
        // « peut-être » devient 2 mots après normalisation : le nom (2 premiers mots) reste bien aligné
        var v = ConfidenceCheck.Evaluate(H(("ok", 0.9), ("regis", 0.9), ("peut-être", 0.8), ("mets", 0.8)), 2, 0.75);
        Assert.True(v.Accepted);
        var bad = ConfidenceCheck.Evaluate(H(("ok", 0.9), ("regis", 0.9), ("peut-être", 0.2), ("mets", 0.2)), 2, 0.75);
        Assert.False(bad.Accepted);
    }

    [Fact]
    public void Sans_detail_par_mot_on_retombe_sur_la_confiance_globale()
    {
        Assert.True(ConfidenceCheck.Evaluate(new Heard("ok regis mets lol", 0.9), 2, 0.75).Accepted);
        var v = ConfidenceCheck.Evaluate(new Heard("ok regis mets lol", 0.5), 2, 0.75);
        Assert.False(v.Accepted);
        Assert.Equal(0.5, v.Score, 3);
    }

    [Fact]
    public void Un_nom_suivi_de_rien_est_juge_sur_le_nom_seul()
        => Assert.True(ConfidenceCheck.Evaluate(H(("ok", 0.9), ("regis", 0.9)), 2, 0.75).Accepted);

    [Fact]
    public void Le_seuil_par_defaut_est_075()
        => Assert.Equal(0.75, new AppSettings().MinConfidence);
}
