using YesOrYesVault.Core.Crypto;

namespace YesOrYesVault.Core.Tests;

public class PasswordToolsTests
{
    [Theory]
    [InlineData(8)]
    [InlineData(20)]
    [InlineData(64)]
    public void Generator_respeta_la_longitud(int length)
    {
        Assert.Equal(length, PasswordGenerator.Generate(new PasswordOptions(Length: length)).Length);
    }

    [Fact]
    public void Generator_solo_digitos_genera_solo_digitos()
    {
        string password = PasswordGenerator.Generate(
            new PasswordOptions(Uppercase: false, Lowercase: false, Symbols: false, AvoidAmbiguous: false));

        Assert.All(password, c => Assert.True(char.IsDigit(c)));
    }

    [Fact]
    public void Generator_sin_parecidos_no_usa_caracteres_ambiguos()
    {
        for (int i = 0; i < 50; i++)
        {
            string password = PasswordGenerator.Generate(new PasswordOptions(Length: 64));
            Assert.DoesNotContain(password, c => "lIO01".Contains(c));
        }
    }

    [Fact]
    public void Generator_incluye_cada_tipo_elegido()
    {
        string password = PasswordGenerator.Generate(new PasswordOptions(Length: 8));

        Assert.Contains(password, char.IsLower);
        Assert.Contains(password, char.IsUpper);
        Assert.Contains(password, char.IsDigit);
        Assert.Contains(password, c => !char.IsLetterOrDigit(c));
    }

    [Fact]
    public void Generator_sin_tipos_falla()
    {
        Assert.Throws<ArgumentException>(() => PasswordGenerator.Generate(
            new PasswordOptions(Uppercase: false, Lowercase: false, Digits: false, Symbols: false)));
    }

    [Fact]
    public void Fuerza_de_vacia_es_cero()
    {
        Assert.Equal(0, PasswordStrength.Evaluate("").Score);
    }

    [Fact]
    public void Fuerza_de_una_larga_y_variada_es_muy_fuerte()
    {
        // Fija (no generada) para que la prueba no dependa del azar
        Assert.Equal(4, PasswordStrength.Evaluate("xK9#mQ2$vL7@pR4!tZ8&").Score);
    }

    [Theory]
    [InlineData("123456")]
    [InlineData("hola")]
    public void Fuerza_de_las_obvias_es_debil(string password)
    {
        Assert.Equal(1, PasswordStrength.Evaluate(password).Score);
    }

    [Fact]
    public void Palabra_comun_con_cambios_no_pasa_de_regular()
    {
        var result = PasswordStrength.Evaluate("P4ssw0rd-Muy-Larga-2026!");

        Assert.True(result.Score <= 2);
        Assert.Equal("contiene una palabra o secuencia común", result.Detail);
    }
}
