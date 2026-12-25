using FixedIncome.Domain.Common;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;

namespace FixedIncome.Domain.Tests.Entities;

// RN-21 (F16, D-14): caracteres aceitos e recusados no nome e no emissor. Os casos vão pelo
// código do caractere, para nenhum invisível ficar literal no fonte.
public class FixedIncomeAssetCharacterTests
{
    private const string RefusedName = "O nome tem um caractere que não pode ser usado. Digite de novo.";
    private const string RefusedIssuer = "O banco ou emissor tem um caractere que não pode ser usado. Digite de novo.";
    private const string EmptyName = "Informe um nome com até 120 caracteres.";
    private const string EmptyIssuer = "Informe um banco ou emissor com até 120 caracteres.";

    public static TheoryData<int, string> RefusedCharactersInEachPosition()
    {
        int[] codePoints =
        [
            // Categoria Cc.
            0x0000, 0x0001, 0x0009, 0x000A, 0x000D, 0x001F, 0x007F, 0x0085, 0x009F,
            // Separadores de linha e de parágrafo.
            0x2028, 0x2029,
            // Bidi_Control.
            0x061C, 0x200E, 0x200F, 0x202A, 0x202C, 0x202E, 0x2066, 0x2069
        ];
        // No meio, no início e no fim.
        string[] templates = ["CDB{0}Banco", "{0}CDB", "CDB{0}"];

        var cases = new TheoryData<int, string>();
        foreach (var codePoint in codePoints)
        {
            foreach (var template in templates)
            {
                cases.Add(codePoint, template);
            }
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(RefusedCharactersInEachPosition))]
    public void Caractere_recusado_e_rejeitado_no_nome_e_no_emissor_em_qualquer_posicao(int codePoint, string template)
    {
        // Arrange
        var text = string.Format(template, char.ConvertFromUtf32(codePoint));

        // Act
        var name = Assert.Throws<DomainException>(() => CreateAsset(name: text));
        var issuer = Assert.Throws<DomainException>(() => CreateAsset(issuer: text));

        // Assert
        AssertRefusal(name, RefusedName, "name");
        AssertRefusal(issuer, RefusedIssuer, "issuer");
    }

    [Theory]
    [InlineData(0x0020)]
    [InlineData(0x007E)]
    [InlineData(0x00A0)]
    [InlineData(0x00AD)]
    [InlineData(0x061B)]
    [InlineData(0x061D)]
    [InlineData(0x200B)]
    [InlineData(0x200C)]
    [InlineData(0x200D)]
    [InlineData(0x2010)]
    [InlineData(0x2027)]
    [InlineData(0x202F)]
    [InlineData(0x206A)]
    [InlineData(0xFE0F)]
    [InlineData(0xFEFF)]
    public void Vizinho_dos_recusados_e_invisivel_no_meio_de_texto_visivel_sao_aceitos(int codePoint)
    {
        // Arrange
        var text = $"CDB{char.ConvertFromUtf32(codePoint)}Banco";

        // Act
        var asset = CreateAsset(name: text, issuer: text);

        // Assert
        Assert.Equal(text, asset.Name);
        Assert.Equal(text, asset.Issuer);
    }

    [Theory]
    // Espaço em branco, como antes.
    [InlineData(0x0020)]
    [InlineData(0x000A)]
    [InlineData(0x2028)]
    [InlineData(0x3000)]
    // Categoria Cf, inclusive os que mudam a direção do texto e as etiquetas.
    [InlineData(0x00AD)]
    [InlineData(0x180E)]
    [InlineData(0x200B)]
    [InlineData(0x200D)]
    [InlineData(0x200E)]
    [InlineData(0x202E)]
    [InlineData(0x2060)]
    [InlineData(0x206A)]
    [InlineData(0xFEFF)]
    [InlineData(0xE0001)]
    [InlineData(0xE0020)]
    [InlineData(0xE007F)]
    // Seletores de variação, nas bordas de cada faixa.
    [InlineData(0x180B)]
    [InlineData(0x180D)]
    [InlineData(0x180F)]
    [InlineData(0xFE00)]
    [InlineData(0xFE0F)]
    [InlineData(0xE0100)]
    [InlineData(0xE01EF)]
    // Os demais invisíveis da D-14.
    [InlineData(0x034F)]
    [InlineData(0x115F)]
    [InlineData(0x1160)]
    [InlineData(0x2800)]
    [InlineData(0x3164)]
    [InlineData(0xFFA0)]
    // Default_Ignorable_Code_Point que não é Cf, inclusive os ainda sem atribuição.
    [InlineData(0x17B4)]
    [InlineData(0x17B5)]
    [InlineData(0x2065)]
    [InlineData(0xFFF0)]
    [InlineData(0xFFF8)]
    [InlineData(0xE0000)]
    [InlineData(0xE0080)]
    [InlineData(0xE00FF)]
    [InlineData(0xE01F0)]
    [InlineData(0xE0FFF)]
    // Vizinhos das faixas novas que já são Cf.
    [InlineData(0x2064)]
    [InlineData(0x2066)]
    [InlineData(0xFFF9)]
    public void Texto_so_com_espacos_e_invisiveis_conta_como_vazio(int codePoint)
    {
        // Arrange
        var text = $" {char.ConvertFromUtf32(codePoint)}{char.ConvertFromUtf32(codePoint)} ";

        // Act
        var name = Assert.Throws<DomainException>(() => CreateAsset(name: text));
        var issuer = Assert.Throws<DomainException>(() => CreateAsset(issuer: text));

        // Assert
        AssertRefusal(name, EmptyName, "name");
        AssertRefusal(issuer, EmptyIssuer, "issuer");
    }

    [Theory]
    [InlineData(0x034E)]
    [InlineData(0x0350)]
    [InlineData(0x115E)]
    [InlineData(0x1161)]
    [InlineData(0x180A)]
    [InlineData(0x1810)]
    [InlineData(0x27FF)]
    [InlineData(0x2801)]
    [InlineData(0x3163)]
    [InlineData(0x3165)]
    [InlineData(0xFDFF)]
    [InlineData(0xFE10)]
    [InlineData(0xFF9F)]
    [InlineData(0xFFA1)]
    [InlineData(0x17B3)]
    [InlineData(0x17B6)]
    [InlineData(0xFFEF)]
    [InlineData(0xDFFFF)]
    [InlineData(0xE1000)]
    public void Vizinho_dos_invisiveis_nao_conta_como_vazio(int codePoint)
    {
        // Arrange
        var text = char.ConvertFromUtf32(codePoint);

        // Act
        var asset = CreateAsset(name: text, issuer: text);

        // Assert
        Assert.Equal(text, asset.Name);
        Assert.Equal(text, asset.Issuer);
    }

    [Fact]
    public void Nome_e_emissor_nulos_contam_como_vazios()
    {
        // Act
        var name = Assert.Throws<DomainException>(() => CreateAsset(name: null!));
        var issuer = Assert.Throws<DomainException>(
            () => new FixedIncomeAsset(TestOwner.Id, "CDB", null!, AssetType.Cdb, IndexType.PreFixed, 10m, Issue, Maturity));

        // Assert
        AssertRefusal(name, EmptyName, "name");
        AssertRefusal(issuer, EmptyIssuer, "issuer");
    }

    [Theory]
    // Família com U+200D.
    [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467")]
    // Bandeira do Brasil.
    [InlineData("\U0001F1E7\U0001F1F7")]
    // Bandeira da Inglaterra, com caracteres de etiqueta.
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F")]
    // Tom de pele.
    [InlineData("\U0001F44D\U0001F3FD")]
    // Coração com seletor de variação.
    [InlineData("\u2764\uFE0F")]
    // Acento combinado.
    [InlineData("Cre\u0301dito")]
    // Árabe e hebraico sem controles de direção.
    [InlineData("\u0628\u0646\u0643")]
    [InlineData("\u05D1\u05E0\u05E7")]
    public void Emoji_composto_acento_e_outro_alfabeto_sao_aceitos(string text)
    {
        // Act
        var asset = CreateAsset(name: text, issuer: text);

        // Assert
        Assert.Equal(text, asset.Name);
        Assert.Equal(text, asset.Issuer);
    }

    [Fact]
    public void Texto_so_com_controle_que_nao_e_espaco_e_recusado_pelo_caractere()
    {
        // Act
        var exception = Assert.Throws<DomainException>(() => CreateAsset(name: "\u0000"));

        // Assert
        AssertRefusal(exception, RefusedName, "name");
    }

    [Fact]
    public void Tamanho_e_vazio_vem_antes_do_caractere_recusado()
    {
        // Act
        var tooLong = Assert.Throws<DomainException>(() => CreateAsset(name: new string('A', 120) + "\u0000"));
        var emptyIssuer = Assert.Throws<DomainException>(() => CreateAsset(name: "A\u0000", issuer: " "));
        var both = Assert.Throws<DomainException>(() => CreateAsset(name: "A\u0000", issuer: "B\u0000"));

        // Assert
        AssertRefusal(tooLong, EmptyName, "name");
        AssertRefusal(emptyIssuer, EmptyIssuer, "issuer");
        AssertRefusal(both, RefusedName, "name");
    }

    [Theory]
    [InlineData("CDB\nX", "Banco", RefusedName, "name")]
    [InlineData("CDB", "Banco\u202E", RefusedIssuer, "issuer")]
    [InlineData("\u200B", "Banco", EmptyName, "name")]
    [InlineData("CDB", "\u3164", EmptyIssuer, "issuer")]
    public void Update_recusa_o_texto_sem_alterar_o_titulo(string name, string issuer, string message, string field)
    {
        // Arrange
        var asset = CreateAsset();

        // Act
        var exception = Assert.Throws<DomainException>(
            () => asset.Update(name, issuer, 11m, Issue, Maturity, hasPositions: false));

        // Assert
        AssertRefusal(exception, message, field);
        Assert.Equal("CDB", asset.Name);
        Assert.Equal("Banco", asset.Issuer);
        Assert.Equal(10m, asset.Rate);
    }

    private static readonly DateOnly Issue = new(2025, 1, 2);
    private static readonly DateOnly Maturity = new(2027, 1, 4);

    private static FixedIncomeAsset CreateAsset(string name = "CDB", string issuer = "Banco") =>
        new(TestOwner.Id, name, issuer, AssetType.Cdb, IndexType.PreFixed, 10m, Issue, Maturity);

    private static void AssertRefusal(DomainException exception, string message, string field)
    {
        Assert.Equal(message, exception.Message);
        Assert.Equal([field], exception.Fields);
        Assert.Null(exception.Detail);
    }
}
