using System.Text;
using System.Text.Json;
using ConexaoSolidaria.DonationWorker.Data;
using ConexaoSolidaria.DonationWorker.Messaging;
using ConexaoSolidaria.Shared.RabbitMq;
using ConexaoSolidaria.Shared.RabbitMq.Consumer;
using RabbitMQ.Client;

namespace ConexaoSolidaria.DonationWorker.Consumers;

public class DoacaoRecebidaConsumer(
    ICampanhaArrecadacaoRepository repository,
    ILogger<DoacaoRecebidaConsumer> logger) : IRabbitMqClientConsumer<DonationWorkerRabbitMqConfiguration>
{
    public async Task<ClientConsumerResponse> Handle(
        ulong deliveryTag,
        bool redelivered,
        IReadOnlyBasicProperties properties,
        byte[] body,
        CancellationToken cancellationToken = default)
    {
        DoacaoRecebidaEvent? evento;
        try
        {
            evento = JsonSerializer.Deserialize<DoacaoRecebidaEvent>(Encoding.UTF8.GetString(body));
        }
        catch (JsonException exception)
        {
            // Mensagem malformada nunca vai ficar valida com retry - ack (descarta) e loga.
            logger.LogError(exception, "Mensagem DoacaoRecebidaEvent malformada, descartando");
            return ClientConsumerResponse.Success();
        }

        if (evento is null || evento.Valor <= 0)
        {
            logger.LogWarning("DoacaoRecebidaEvent invalido, descartando");
            return ClientConsumerResponse.Success();
        }

        var (campanhaEncontrada, jaProcessada) = await repository.SomarValorArrecadadoAsync(
            evento.DoacaoId, evento.CampanhaId, evento.DoadorId, evento.Valor, evento.RecebidaEm, cancellationToken);

        if (jaProcessada)
        {
            logger.LogInformation(
                "Doacao {DoacaoId} ja tinha sido processada - redelivery do RabbitMQ, ignorando", evento.DoacaoId);
            return ClientConsumerResponse.Success();
        }

        if (!campanhaEncontrada)
        {
            logger.LogError(
                "Campanha {CampanhaId} nao encontrada para a doacao {DoacaoId}", evento.CampanhaId, evento.DoacaoId);
            return ClientConsumerResponse.Success(); // nao adianta reprocessar, campanha nao existe
        }

        logger.LogInformation(
            "Doacao {DoacaoId} de {Valor:C} somada a campanha {CampanhaId}", evento.DoacaoId, evento.Valor, evento.CampanhaId);

        return ClientConsumerResponse.Success();
    }
}
