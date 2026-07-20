using ConexaoSolidaria.DonationWorker.Consumers;
using ConexaoSolidaria.DonationWorker.Data;
using ConexaoSolidaria.DonationWorker.Messaging;
using ConexaoSolidaria.Shared.RabbitMq.Configuration;
using Npgsql;
using Prometheus;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres nao configurada.");

builder.Services.AddNpgsqlDataSource(connectionString);
builder.Services.AddSingleton<ICampanhaArrecadacaoRepository, CampanhaArrecadacaoRepository>();

builder.Services.AddRabbitMqClient<DonationWorkerRabbitMqConfiguration>();
builder.Services.AddRabbitMqClientConsumer<DonationWorkerRabbitMqConfiguration, DoacaoRecebidaConsumer>(
    exchange: "conexao-solidaria.doacoes",
    routingKey: "doacao-recebida");

builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseHttpMetrics();
app.MapHealthChecks("/health");
app.MapMetrics("/metrics");

await app.RunAsync();
