using Npgsql;

namespace ConexaoSolidaria.DonationWorker.Data;

// UPDATE direto via ADO.NET - o worker so faz essa unica operacao, nao
// justifica subir um DbContext/EF Core so pra isso (o schema ja existe,
// criado pelas migrations do conexao-solidaria-campaign-api, inclusive a
// tabela doacoes_processadas usada aqui pra dedupe de redelivery do RabbitMQ).
public class CampanhaArrecadacaoRepository(NpgsqlDataSource dataSource) : ICampanhaArrecadacaoRepository
{
    // "AplicadoEm IS NULL" e o que faz o upsert idempotente de verdade: se o
    // campaign-api ja inseriu a linha antes (Idempotency-Key, AplicadoEm
    // ainda nulo), o ON CONFLICT DO UPDATE preenche AplicadoEm agora e a
    // soma roda pela primeira vez. Se AplicadoEm ja tinha sido preenchido
    // (redelivery do RabbitMQ), a clausula WHERE do DO UPDATE nao bate,
    // RETURNING nao devolve nada e a soma nao roda de novo. So checar
    // "a linha existe" (sem essa distincao) faria a soma nunca rodar pras
    // doacoes que o campaign-api ja registrou - o insert dele bloquearia
    // o do worker via ON CONFLICT DO NOTHING antes desse fix.
    private const string Sql = """
        WITH upsert AS (
            INSERT INTO doacoes_processadas ("Id", "CampanhaId", "DoadorId", "Valor", "CriadoEm", "AplicadoEm")
            VALUES (@doacaoId, @campanhaId, @doadorId, @valor, @recebidaEm, now())
            ON CONFLICT ("Id") DO UPDATE SET "AplicadoEm" = now()
                WHERE doacoes_processadas."AplicadoEm" IS NULL
            RETURNING doacoes_processadas."Id"
        ),
        atualizado AS (
            UPDATE campanhas
            SET "ValorTotalArrecadado" = "ValorTotalArrecadado" + @valor
            WHERE "Id" = @campanhaId AND EXISTS (SELECT 1 FROM upsert)
            RETURNING "Id"
        )
        SELECT
            EXISTS (SELECT 1 FROM upsert) AS foi_aplicado,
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

        var foiAplicado = reader.GetBoolean(0);
        var foiAtualizado = reader.GetBoolean(1);

        // Se nao aplicou agora, ja tinha sido aplicado antes (redelivery) -
        // a campanha ja foi validada/atualizada na primeira vez, nao importa aqui.
        return foiAplicado ? (CampanhaEncontrada: foiAtualizado, JaProcessada: false) : (CampanhaEncontrada: true, JaProcessada: true);
    }
}
