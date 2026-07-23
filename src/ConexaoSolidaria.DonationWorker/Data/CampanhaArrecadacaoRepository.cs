using Npgsql;

namespace ConexaoSolidaria.DonationWorker.Data;

// UPDATE direto via ADO.NET - o worker so faz essa unica operacao, nao
// justifica subir um DbContext/EF Core so pra isso (o schema ja existe,
// criado pelas migrations do conexao-solidaria-campaign-api, inclusive a
// tabela doacoes_processadas usada aqui pra dedupe de redelivery do RabbitMQ).
public class CampanhaArrecadacaoRepository(NpgsqlDataSource dataSource) : ICampanhaArrecadacaoRepository
{
    private const string Sql = """
        WITH inserted AS (
            INSERT INTO doacoes_processadas ("Id", "CampanhaId", "DoadorId", "Valor", "CriadoEm")
            VALUES (@doacaoId, @campanhaId, @doadorId, @valor, @recebidaEm)
            ON CONFLICT ("Id") DO NOTHING
            RETURNING "Id"
        ),
        atualizado AS (
            UPDATE campanhas
            SET "ValorTotalArrecadado" = "ValorTotalArrecadado" + @valor
            WHERE "Id" = @campanhaId AND EXISTS (SELECT 1 FROM inserted)
            RETURNING "Id"
        )
        SELECT
            EXISTS (SELECT 1 FROM inserted) AS foi_inserido,
            EXISTS (SELECT 1 FROM atualizado) AS foi_atualizado
        """;

    public async Task<(bool CampanhaEncontrada, bool JaProcessada)> SomarValorArrecadadoAsync(
        Guid doacaoId, Guid campanhaId, Guid doadorId, decimal valor, DateTime recebidaEm, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(Sql, connection);

        command.Parameters.AddWithValue("doacaoId", doacaoId);
        command.Parameters.AddWithValue("campanhaId", campanhaId);
        command.Parameters.AddWithValue("doadorId", doadorId);
        command.Parameters.AddWithValue("valor", valor);
        command.Parameters.AddWithValue("recebidaEm", recebidaEm);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);

        var foiInserido = reader.GetBoolean(0);
        var foiAtualizado = reader.GetBoolean(1);

        // Se nao inseriu, ja era processado antes (redelivery) - a campanha
        // ja foi validada/atualizada na primeira vez, nao importa aqui.
        return foiInserido ? (CampanhaEncontrada: foiAtualizado, JaProcessada: false) : (CampanhaEncontrada: true, JaProcessada: true);
    }
}
