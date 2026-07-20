using ConexaoSolidaria.Shared.RabbitMq;

namespace ConexaoSolidaria.DonationWorker.Messaging;

public class DonationWorkerRabbitMqConfiguration : IRabbitMqClientConfiguration
{
    public string JsonFile => "rabbitmq-settings.json";
}
