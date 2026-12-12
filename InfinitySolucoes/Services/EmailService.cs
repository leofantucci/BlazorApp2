using Resend;

namespace InfinitySolucoes.Services;

public class EmailService
{
    private readonly IResend _resend;
    private readonly IConfiguration _config;
    private readonly ILogger<EmailService> _logger;

    public EmailService(IResend resend, IConfiguration config, ILogger<EmailService> logger)
    {
        _resend = resend;
        _config = config;
        _logger = logger;
    }

    public async Task EnviarInteresseAsync(
        string nome, string empresa, string contato, string segmento, string descricao)
    {
        var destino = _config["Resend:EmailDestino"]
            ?? throw new InvalidOperationException("Resend:EmailDestino não configurado.");
        var remetente = _config["Resend:EmailRemetente"]
            ?? throw new InvalidOperationException("Resend:EmailRemetente não configurado.");

        var corpoHtml = $@"
            <h2>Novo interesse no Sistema Infinity</h2>
            <p><strong>Nome:</strong> {System.Net.WebUtility.HtmlEncode(nome)}</p>
            <p><strong>Empresa:</strong> {System.Net.WebUtility.HtmlEncode(empresa)}</p>
            <p><strong>Contato:</strong> {System.Net.WebUtility.HtmlEncode(contato)}</p>
            <p><strong>Segmento:</strong> {System.Net.WebUtility.HtmlEncode(segmento)}</p>
            <hr />
            <p><strong>O que busca:</strong></p>
            <p>{System.Net.WebUtility.HtmlEncode(descricao).Replace("\n", "<br/>")}</p>";

        var mensagem = new EmailMessage
        {
            From = remetente,
            Subject = "Novo interesse - Sistema de Gestão Infinity",
            HtmlBody = corpoHtml
        };
        mensagem.To.Add(destino);

        await _resend.EmailSendAsync(mensagem);

        _logger.LogInformation("E-mail de interesse enviado para {Destino}", destino);
    }

    public async Task EnviarServicoPersonalizadoAsync(
        string nome, string contato, string descricao)
    {
        var destino = _config["Resend:EmailDestino"]
            ?? throw new InvalidOperationException("Resend:EmailDestino não configurado.");
        var remetente = _config["Resend:EmailRemetente"]
            ?? throw new InvalidOperationException("Resend:EmailRemetente não configurado.");

        var corpoHtml = $@"
            <h2>Novo interesse - Serviços Personalizados</h2>
            <p><strong>Nome:</strong> {System.Net.WebUtility.HtmlEncode(nome)}</p>
            <p><strong>Contato:</strong> {System.Net.WebUtility.HtmlEncode(contato)}</p>
            <hr />
            <p><strong>Descrição do projeto:</strong></p>
            <p>{System.Net.WebUtility.HtmlEncode(descricao).Replace("\n", "<br/>")}</p>";

        var mensagem = new EmailMessage
        {
            From = remetente,
            Subject = "Novo interesse - Serviços Personalizados",
            HtmlBody = corpoHtml
        };
        mensagem.To.Add(destino);

        await _resend.EmailSendAsync(mensagem);

        _logger.LogInformation("E-mail de serviços personalizados enviado para {Destino}", destino);
    }
}