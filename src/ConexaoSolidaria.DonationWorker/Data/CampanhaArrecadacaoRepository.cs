using Npgsql;

namespace ConexaoSolidaria.DonationWorker.Data;

// UPDATE direto via ADO.NET - o worker so faz essa unica operacao, nao
// justifica subir um DbContext/EF Core so pra isso (o schema ja existe,
// criado pelas migrations do conexao-solidaria-campaign-api).
public class CampanhaArrecadacaoRepository(NpgsqlDataSource dataSource) : ICampanhaArrecadacaoRepository
{
    private const string Sql = """
        UPDATE campanhas
        SET "ValorTotalArrecadado" = "ValorTotalArrecadado" + @valor
        WHERE "Id" = @campanhaId
        """;

    public async Task<bool> SomarValorArrecadadoAsync(Guid campanhaId, decimal valor, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(Sql, connection);

        command.Parameters.AddWithValue("valor", valor);
        command.Parameters.AddWithValue("campanhaId", campanhaId);

        var linhasAfetadas = await command.ExecuteNonQueryAsync(cancellationToken);

        return linhasAfetadas > 0;
    }
}
