using YesOrYesVault.Core.Crypto;

namespace YesOrYesVault.Core.Tests;

public class InvitationCodeTests
{
    [Fact]
    public void Codigo_TieneFormatoDe6GruposDe4()
    {
        string code = InvitationCode.Generate();

        Assert.Matches("^([0-9A-HJKMNP-TV-Z]{4}-){5}[0-9A-HJKMNP-TV-Z]{4}$", code);
    }

    [Fact]
    public void Codigo_SeNormalizaTolerante()
    {
        string code = InvitationCode.Generate();
        string normalized = InvitationCode.Normalize(code);

        Assert.Equal(24, normalized.Length);
        Assert.Equal(normalized, InvitationCode.Normalize(code.ToLowerInvariant().Replace("-", " ")));
        Assert.Equal(code, InvitationCode.Format(normalized));
    }

    [Fact]
    public void Codigo_ConfusionesComunesSeCorrigen()
    {
        // O → 0, I/L → 1
        Assert.Equal(
            InvitationCode.Normalize("0000-1111-0000-1111-0000-1111"),
            InvitationCode.Normalize("oooo-iiii-OOOO-llll-0000-1111"));
    }

    [Fact]
    public void Codigo_RechazaLongitudOCaracteresInvalidos()
    {
        Assert.Throws<FormatException>(() => InvitationCode.Normalize("ABCD-EFGH"));
        Assert.Throws<FormatException>(() => InvitationCode.Normalize("UUUU-UUUU-UUUU-UUUU-UUUU-UUUU"));
    }

    [Fact]
    public void Codigo_NoRepite()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => InvitationCode.Generate()).ToHashSet();
        Assert.Equal(200, codes.Count);
    }
}
