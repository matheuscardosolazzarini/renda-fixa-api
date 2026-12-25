using System.Globalization;
using FixedIncome.Domain.Common;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;
using FixedIncome.Domain.Tests.TestData;
using FixedIncome.Domain.ValueObjects;

namespace FixedIncome.Domain.Tests.Entities;

public class FixedIncomeAssetTests
{
    [Fact]
    public void Construcao_valida_atribui_todas_as_propriedades()
    {
        // Arrange
        var issueDate = new DateOnly(2024, 1, 1);
        var maturityDate = new DateOnly(2026, 1, 1);

        // Act
        var asset = new FixedIncomeAsset(
            TestOwner.Id,
            "CDB Banco X", "Banco X", AssetType.Cdb, IndexType.PreFixed, 12m, issueDate, maturityDate);

        // Assert
        Assert.Equal("CDB Banco X", asset.Name);
        Assert.Equal("Banco X", asset.Issuer);
        Assert.Equal(AssetType.Cdb, asset.AssetType);
        Assert.Equal(IndexType.PreFixed, asset.IndexType);
        Assert.Equal(12m, asset.Rate);
        Assert.Equal(issueDate, asset.IssueDate);
        Assert.Equal(maturityDate, asset.MaturityDate);
    }

    [Fact]
    public void Investimento_guarda_a_conta_dona()
    {
        // Arrange
        var ownerId = Guid.NewGuid();

        // Act
        var asset = new FixedIncomeAsset(ownerId, "CDB Banco X", "Banco X", AssetType.Cdb, IndexType.PreFixed, 12m,
            new DateOnly(2024, 1, 1), new DateOnly(2026, 1, 1));

        // Assert
        Assert.Equal(ownerId, asset.OwnerId);
    }

    [Fact]
    public void Investimento_sem_conta_dona_e_rejeitado_sem_apontar_campo_do_pedido()
    {
        // Arrange
        var ownerId = Guid.Empty;

        // Act
        Action act = () => new FixedIncomeAsset(ownerId, "CDB Banco X", "Banco X", AssetType.Cdb, IndexType.PreFixed, 12m,
            new DateOnly(2024, 1, 1), new DateOnly(2026, 1, 1));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("Não identificamos a conta dona deste investimento.", exception.Message);
        Assert.Empty(exception.Fields);
    }

    [Fact]
    public void Alteracao_do_investimento_mantem_a_conta_dona()
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, rate: 12m);

        // Act
        asset.Update("Outro nome", "Outro banco", 13m, asset.IssueDate, asset.MaturityDate, hasPositions: false);

        // Assert
        Assert.Equal(TestOwner.Id, asset.OwnerId);
    }

    [Fact]
    public void Conta_dona_nao_pode_ser_trocada_depois_da_criacao()
    {
        // Arrange
        var type = typeof(FixedIncomeAsset);

        // Act
        var property = type.GetProperty(nameof(FixedIncomeAsset.OwnerId))!;

        // Assert
        Assert.False(property.CanWrite);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Nome_vazio_ou_em_branco_e_rejeitado(string name)
    {
        // Arrange
        var issueDate = new DateOnly(2024, 1, 1);
        var maturityDate = new DateOnly(2026, 1, 1);

        // Act
        Action act = () => new FixedIncomeAsset(
            TestOwner.Id,
            name, "Banco X", AssetType.Cdb, IndexType.PreFixed, 12m, issueDate, maturityDate);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Fact]
    public void Nome_com_mais_de_120_caracteres_e_rejeitado()
    {
        // Arrange
        var name = new string('A', 121);
        var issueDate = new DateOnly(2024, 1, 1);
        var maturityDate = new DateOnly(2026, 1, 1);

        // Act
        Action act = () => new FixedIncomeAsset(
            TestOwner.Id,
            name, "Banco X", AssetType.Cdb, IndexType.PreFixed, 12m, issueDate, maturityDate);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Emissor_vazio_ou_em_branco_e_rejeitado(string issuer)
    {
        // Arrange
        var issueDate = new DateOnly(2024, 1, 1);
        var maturityDate = new DateOnly(2026, 1, 1);

        // Act
        Action act = () => new FixedIncomeAsset(
            TestOwner.Id,
            "CDB Banco X", issuer, AssetType.Cdb, IndexType.PreFixed, 12m, issueDate, maturityDate);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Fact]
    public void Emissor_com_mais_de_120_caracteres_e_rejeitado()
    {
        // Arrange
        var issuer = new string('A', 121);
        var issueDate = new DateOnly(2024, 1, 1);
        var maturityDate = new DateOnly(2026, 1, 1);

        // Act
        Action act = () => new FixedIncomeAsset(
            TestOwner.Id,
            "CDB Banco X", issuer, AssetType.Cdb, IndexType.PreFixed, 12m, issueDate, maturityDate);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Taxa_menor_ou_igual_a_zero_e_rejeitada(decimal rate)
    {
        // Arrange
        var issueDate = new DateOnly(2024, 1, 1);
        var maturityDate = new DateOnly(2026, 1, 1);

        // Act
        Action act = () => new FixedIncomeAsset(
            TestOwner.Id,
            "CDB Banco X", "Banco X", AssetType.Cdb, IndexType.PreFixed, rate, issueDate, maturityDate);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Vencimento_anterior_ou_igual_a_emissao_e_rejeitado(int offsetDays)
    {
        // Arrange
        var issueDate = new DateOnly(2024, 1, 1);
        var maturityDate = issueDate.AddDays(offsetDays);

        // Act
        Action act = () => new FixedIncomeAsset(
            TestOwner.Id,
            "CDB Banco X", "Banco X", AssetType.Cdb, IndexType.PreFixed, 12m, issueDate, maturityDate);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Theory]
    [InlineData(AssetType.Cdb, false)]
    [InlineData(AssetType.Lci, true)]
    [InlineData(AssetType.Lca, true)]
    [InlineData(AssetType.TreasuryBond, false)]
    public void IsTaxExempt_reflete_a_isencao_por_tipo_de_titulo(AssetType assetType, bool expectedExempt)
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, rate: 10m, assetType: assetType);

        // Act
        var isExempt = asset.IsTaxExempt();

        // Assert
        Assert.Equal(expectedExempt, isExempt);
    }

    [Fact]
    public void Update_com_aportes_altera_nome_emissor_e_taxa_mantendo_as_datas()
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, rate: 12m);

        // Act
        asset.Update("Novo Nome", "Novo Emissor", 15m, asset.IssueDate, asset.MaturityDate, hasPositions: true);

        // Assert
        Assert.Equal("Novo Nome", asset.Name);
        Assert.Equal("Novo Emissor", asset.Issuer);
        Assert.Equal(15m, asset.Rate);
    }

    [Fact]
    public void Update_com_aportes_rejeita_alteracao_da_data_de_emissao()
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, rate: 12m);
        var novaIssueDate = asset.IssueDate.AddDays(1);

        // Act
        Action act = () => asset.Update(
            asset.Name, asset.Issuer, asset.Rate, novaIssueDate, asset.MaturityDate, hasPositions: true);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Fact]
    public void Update_com_aportes_rejeita_alteracao_da_data_de_vencimento()
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, rate: 12m);
        var novaMaturityDate = asset.MaturityDate.AddDays(1);

        // Act
        Action act = () => asset.Update(
            asset.Name, asset.Issuer, asset.Rate, asset.IssueDate, novaMaturityDate, hasPositions: true);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Fact]
    public void Update_sem_aportes_permite_alterar_as_datas()
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, rate: 12m);
        var novaIssueDate = asset.IssueDate.AddDays(1);
        var novaMaturityDate = asset.MaturityDate.AddDays(1);

        // Act
        asset.Update(asset.Name, asset.Issuer, asset.Rate, novaIssueDate, novaMaturityDate, hasPositions: false);

        // Assert
        Assert.Equal(novaIssueDate, asset.IssueDate);
        Assert.Equal(novaMaturityDate, asset.MaturityDate);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Update_com_nome_vazio_ou_em_branco_e_rejeitado(string name)
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, rate: 12m);

        // Act
        Action act = () => asset.Update(
            name, asset.Issuer, asset.Rate, asset.IssueDate, asset.MaturityDate, hasPositions: false);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Update_com_emissor_vazio_ou_em_branco_e_rejeitado(string issuer)
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, rate: 12m);

        // Act
        Action act = () => asset.Update(
            asset.Name, issuer, asset.Rate, asset.IssueDate, asset.MaturityDate, hasPositions: false);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Update_com_taxa_menor_ou_igual_a_zero_e_rejeitada(decimal rate)
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, rate: 12m);

        // Act
        Action act = () => asset.Update(
            asset.Name, asset.Issuer, rate, asset.IssueDate, asset.MaturityDate, hasPositions: false);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Fact]
    public void Update_com_vencimento_anterior_ou_igual_a_emissao_e_rejeitado()
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, rate: 12m);

        // Act
        Action act = () => asset.Update(
            asset.Name, asset.Issuer, asset.Rate, asset.IssueDate, asset.IssueDate, hasPositions: false);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Theory]
    [InlineData(IndexType.PreFixed, 100)]
    [InlineData(IndexType.Ipca, 100)]
    [InlineData(IndexType.Cdi, 500)]
    public void Taxa_no_teto_do_indexador_e_aceita_no_cadastro(IndexType indexType, decimal rate)
    {
        // Arrange
        // Act
        var asset = CriarAsset(indexType, rate);

        // Assert
        Assert.Equal(rate, asset.Rate);
    }

    [Theory]
    [InlineData(IndexType.PreFixed, 100.000001)]
    [InlineData(IndexType.Ipca, 100.000001)]
    [InlineData(IndexType.Cdi, 500.000001)]
    public void Taxa_acima_do_teto_do_indexador_e_rejeitada_no_cadastro(IndexType indexType, decimal rate)
    {
        // Arrange
        Action act = () => CriarAsset(indexType, rate);

        // Act
        var exception = Assert.Throws<DomainException>(act);

        // Assert
        var message = indexType switch
        {
            IndexType.Cdi => "A taxa pode ser no máximo 500% do CDI.",
            IndexType.PreFixed => "A taxa pode ser no máximo 100% ao ano.",
            _ => "A taxa pode ser no máximo 100% ao ano acima da inflação (IPCA)."
        };
        Assert.Equal(message, exception.Message);
    }

    [Theory]
    [InlineData(IndexType.PreFixed, 100)]
    [InlineData(IndexType.Ipca, 100)]
    [InlineData(IndexType.Cdi, 500)]
    public void Update_aceita_taxa_no_teto_do_indexador(IndexType indexType, decimal rate)
    {
        // Arrange
        var asset = CriarAsset(indexType, 12m);

        // Act
        asset.Update(asset.Name, asset.Issuer, rate, asset.IssueDate, asset.MaturityDate, hasPositions: false);

        // Assert
        Assert.Equal(rate, asset.Rate);
    }

    [Theory]
    [InlineData(IndexType.PreFixed, 100.000001)]
    [InlineData(IndexType.Ipca, 100.000001)]
    [InlineData(IndexType.Cdi, 500.000001)]
    public void Update_rejeita_taxa_acima_do_teto_do_indexador(IndexType indexType, decimal rate)
    {
        // Arrange
        var asset = CriarAsset(indexType, 12m);

        // Act
        Action act = () => asset.Update(asset.Name, asset.Issuer, rate, asset.IssueDate, asset.MaturityDate, hasPositions: false);
        var exception = Assert.Throws<DomainException>(act);

        // Assert
        var message = indexType switch
        {
            IndexType.Cdi => "A taxa pode ser no máximo 500% do CDI.",
            IndexType.PreFixed => "A taxa pode ser no máximo 100% ao ano.",
            _ => "A taxa pode ser no máximo 100% ao ano acima da inflação (IPCA)."
        };
        Assert.Equal(message, exception.Message);
        Assert.Equal(12m, asset.Rate);
    }

    [Fact]
    public void Taxa_acima_do_teto_e_com_mais_de_seis_casas_informa_primeiro_o_teto()
    {
        // Arrange
        var rate = 100.0000001m;

        // Act
        Action act = () => CriarAsset(IndexType.PreFixed, rate);
        var exception = Assert.Throws<DomainException>(act);

        // Assert
        Assert.Equal("A taxa pode ser no máximo 100% ao ano.", exception.Message);
    }

    [Fact]
    public void Titulo_materializado_acima_do_teto_continua_projetavel()
    {
        // Arrange
        var issueDate = new DateOnly(2025, 1, 1);
        var asset = CriarAssetMaterializado(IndexType.PreFixed, 101m, issueDate, issueDate.AddYears(2));
        var position = new Position(asset, 100m, issueDate);
        var calendar = TestMarket.Create().Calendar;
        var referenceDate = calendar.BusinessDaysBetween(issueDate, asset.MaturityDate).Take(252).Last().AddDays(1);

        // Act
        var projection = position.Project(asset, referenceDate, TestMarket.Create());

        // Assert
        Assert.Equal(201m, projection.GrossAmount);
    }

    [Fact]
    public void Update_de_titulo_materializado_acima_do_teto_rejeita_a_mesma_taxa()
    {
        // Arrange
        var issueDate = new DateOnly(2025, 1, 1);
        var asset = CriarAssetMaterializado(IndexType.PreFixed, 101m, issueDate, issueDate.AddYears(2));

        // Act
        Action act = () => asset.Update(asset.Name, asset.Issuer, asset.Rate, asset.IssueDate, asset.MaturityDate, false);
        var exception = Assert.Throws<DomainException>(act);

        // Assert
        Assert.Equal("A taxa pode ser no máximo 100% ao ano.", exception.Message);
    }

    private static FixedIncomeAsset CriarAssetMaterializado(IndexType indexType, decimal rate, DateOnly issueDate, DateOnly maturityDate)
    {
        var asset = (FixedIncomeAsset)Activator.CreateInstance(typeof(FixedIncomeAsset), nonPublic: true)!;
        typeof(FixedIncomeAsset).GetProperty(nameof(FixedIncomeAsset.Name))!.SetValue(asset, "CDB Banco X");
        typeof(FixedIncomeAsset).GetProperty(nameof(FixedIncomeAsset.Issuer))!.SetValue(asset, "Banco X");
        typeof(FixedIncomeAsset).GetProperty(nameof(FixedIncomeAsset.AssetType))!.SetValue(asset, AssetType.Cdb);
        typeof(FixedIncomeAsset).GetProperty(nameof(FixedIncomeAsset.IndexType))!.SetValue(asset, indexType);
        typeof(FixedIncomeAsset).GetProperty(nameof(FixedIncomeAsset.Rate))!.SetValue(asset, rate);
        typeof(FixedIncomeAsset).GetProperty(nameof(FixedIncomeAsset.IssueDate))!.SetValue(asset, issueDate);
        typeof(FixedIncomeAsset).GetProperty(nameof(FixedIncomeAsset.MaturityDate))!.SetValue(asset, maturityDate);
        return asset;
    }

    [Theory]
    [InlineData("1000000000000")]
    [InlineData("1000000000000.000001")]
    [InlineData("1000000000000000")]
    public void Taxa_a_partir_de_1e12_e_rejeitada_pelo_teto_da_RN_19(string rate)
    {
        // Arrange
        var value = decimal.Parse(rate, CultureInfo.InvariantCulture);

        // Act
        Action act = () => CriarAsset(IndexType.PreFixed, value);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("A taxa pode ser no máximo 100% ao ano.", exception.Message);
    }

    [Theory]
    [InlineData("1000000000000")]
    [InlineData("1000000000000000")]
    public void Update_com_taxa_acima_do_teto_da_RN_19_e_rejeitado_sem_alterar_o_titulo(string rate)
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, 12m);
        var value = decimal.Parse(rate, CultureInfo.InvariantCulture);

        // Act
        Action act = () => asset.Update(
            asset.Name, asset.Issuer, value, asset.IssueDate, asset.MaturityDate, hasPositions: false);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("A taxa pode ser no máximo 100% ao ano.", exception.Message);
        Assert.Equal(12m, asset.Rate);
    }

    [Fact]
    public void Update_com_taxa_no_teto_do_indexador_e_aceito()
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, 12m);

        // Act
        asset.Update(
            asset.Name, asset.Issuer, 100m, asset.IssueDate, asset.MaturityDate, hasPositions: false);

        // Assert
        Assert.Equal(100m, asset.Rate);
    }

    // B-07: Rate guarda 6 casas; mais que isso o banco arredondaria e a resposta ecoaria outro valor.
    [Theory]
    [InlineData("12")]
    [InlineData("12.5")]
    [InlineData("12.123456")]
    [InlineData("12.1234560")] // zeros à direita não contam como casa decimal
    public void Taxa_com_ate_6_casas_decimais_e_aceita(string rate)
    {
        // Arrange
        var value = decimal.Parse(rate, CultureInfo.InvariantCulture);

        // Act
        var asset = CriarAsset(IndexType.PreFixed, value);

        // Assert
        Assert.Equal(value, asset.Rate);
    }

    [Theory]
    [InlineData("12.1234567")]
    [InlineData("12.123456789")]
    [InlineData("0.0000001")]
    public void Taxa_com_mais_de_6_casas_decimais_e_rejeitada(string rate)
    {
        // Arrange
        var value = decimal.Parse(rate, CultureInfo.InvariantCulture);

        // Act
        Action act = () => CriarAsset(IndexType.PreFixed, value);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("A taxa pode ter no máximo 6 casas decimais.", exception.Message);
    }

    [Fact]
    public void Update_com_taxa_de_mais_de_6_casas_decimais_e_rejeitado()
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, 12m);

        // Act
        Action act = () => asset.Update(
            asset.Name, asset.Issuer, 12.1234567m, asset.IssueDate, asset.MaturityDate, hasPositions: false);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("A taxa pode ter no máximo 6 casas decimais.", exception.Message);
        Assert.Equal(12m, asset.Rate);
    }

    [Fact]
    public void Nome_com_exatamente_120_caracteres_e_aceito()
    {
        // Arrange
        var name = new string('A', 120);

        // Act
        var asset = new FixedIncomeAsset(
            TestOwner.Id,
            name, "Banco X", AssetType.Cdb, IndexType.PreFixed, 12m, new DateOnly(2024, 1, 1), new DateOnly(2026, 1, 1));

        // Assert
        Assert.Equal(name, asset.Name);
    }

    [Fact]
    public void Emissor_com_exatamente_120_caracteres_e_aceito()
    {
        // Arrange
        var issuer = new string('A', 120);

        // Act
        var asset = new FixedIncomeAsset(
            TestOwner.Id,
            "CDB Banco X", issuer, AssetType.Cdb, IndexType.PreFixed, 12m, new DateOnly(2024, 1, 1), new DateOnly(2026, 1, 1));

        // Assert
        Assert.Equal(issuer, asset.Issuer);
    }

    [Fact]
    public void Update_com_nome_e_emissor_de_exatamente_120_caracteres_e_aceito()
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, rate: 12m);
        var name = new string('N', 120);
        var issuer = new string('I', 120);

        // Act
        asset.Update(name, issuer, asset.Rate, asset.IssueDate, asset.MaturityDate, hasPositions: false);

        // Assert
        Assert.Equal(name, asset.Name);
        Assert.Equal(issuer, asset.Issuer);
    }

    [Fact]
    public void Nome_invalido_informa_a_regra_de_tamanho_do_nome()
    {
        // Arrange
        var name = new string('A', 121);

        // Act
        Action act = () => CriarAsset(IndexType.PreFixed, 12m, name: name);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Contains("Informe um nome com até 120 caracteres.", exception.Message);
    }

    [Fact]
    public void Emissor_invalido_informa_a_regra_de_tamanho_do_emissor()
    {
        // Arrange
        var issuer = new string('A', 121);

        // Act
        Action act = () => CriarAsset(IndexType.PreFixed, 12m, issuer: issuer);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Contains("Informe um banco ou emissor com até 120 caracteres.", exception.Message);
    }

    [Fact]
    public void Taxa_zero_informa_que_a_taxa_deve_ser_maior_que_zero()
    {
        // Arrange
        var rate = 0m;

        // Act
        Action act = () => CriarAsset(IndexType.PreFixed, rate);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Contains("A taxa precisa ser maior que zero.", exception.Message);
    }

    [Fact]
    public void Vencimento_igual_a_emissao_informa_que_o_vencimento_deve_ser_posterior()
    {
        // Arrange
        var date = new DateOnly(2024, 1, 1);

        // Act
        Action act = () => new FixedIncomeAsset(
            TestOwner.Id,
            "CDB Banco X", "Banco X", AssetType.Cdb, IndexType.PreFixed, 12m, date, date);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Contains("O vencimento precisa ser depois da emissão.", exception.Message);
    }

    [Fact]
    public void Update_com_aportes_e_data_alterada_informa_que_as_datas_nao_podem_mudar()
    {
        // Arrange
        var asset = CriarAsset(IndexType.PreFixed, rate: 12m);

        // Act
        Action act = () => asset.Update(
            asset.Name, asset.Issuer, asset.Rate, asset.IssueDate.AddDays(1), asset.MaturityDate, hasPositions: true);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Contains("Este investimento tem depósitos, então a emissão e o vencimento não podem mudar.", exception.Message);
    }

    private static FixedIncomeAsset CriarAsset(
        IndexType indexType,
        decimal rate,
        AssetType assetType = AssetType.Cdb,
        string name = "Título Teste",
        string issuer = "Emissor Teste")
    {
        return new FixedIncomeAsset(
            TestOwner.Id,
            name,
            issuer,
            assetType,
            indexType,
            rate,
            new DateOnly(2024, 1, 1),
            new DateOnly(2026, 1, 1));
    }
}
