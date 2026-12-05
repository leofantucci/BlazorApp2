using System.Buffers.Binary;
using Microsoft.EntityFrameworkCore;
using Repositorio;

namespace BlazorApp2.Services;

/// <summary>
/// Valida o contêiner WEBP sem decodificar imagens no processo da aplicação.
/// Isso evita dependência de bibliotecas com licenciamento comercial e reduz
/// a superfície de ataque de parsers de imagem no servidor.
/// </summary>
public sealed class ProdutoComercialFotoService(
    IDbContextFactory<MyDBContext> contextFactory,
    IWebHostEnvironment environment,
    IConfiguration configuration)
{
    public const long TamanhoMaximoBytes = 5 * 1024 * 1024;
    private const int DimensaoMaxima = 6000;
    private const long PixelsMaximos = 24_000_000;
    private const string PrefixoPublico = "/uploads/produtos/";

    private string Diretorio
    {
        get
        {
            var webRoot = environment.WebRootPath;
            if (string.IsNullOrWhiteSpace(webRoot))
                webRoot = Path.Combine(environment.ContentRootPath, "wwwroot");
            var configurado = configuration["PRODUCT_IMAGES_PATH"];
            return string.IsNullOrWhiteSpace(configurado)
                ? Path.Combine(webRoot, "uploads", "produtos")
                : Path.GetFullPath(configurado);
        }
    }

    public async Task<(bool Sucesso, string Mensagem)> SalvarAsync(
        int produtoId, IFormFile? arquivo, CancellationToken cancellationToken = default)
    {
        if (produtoId <= 0 || arquivo is null || arquivo.Length <= 0)
            return (false, "Selecione uma imagem WEBP válida.");
        if (arquivo.Length > TamanhoMaximoBytes)
            return (false, "A imagem deve ter no máximo 5 MB.");
        if (!string.Equals(Path.GetExtension(arquivo.FileName), ".webp", StringComparison.OrdinalIgnoreCase))
            return (false, "Formato não permitido. Envie somente arquivos .webp.");
        if (!string.Equals(arquivo.ContentType, "image/webp", StringComparison.OrdinalIgnoreCase))
            return (false, "O arquivo precisa ser identificado como image/webp.");

        // O tamanho é limitado antes da leitura e o conteúdo é validado por assinatura
        // e estrutura RIFF; extensão e MIME enviados pelo cliente nunca são suficientes.
        byte[] conteudo;
        await using (var entrada = arquivo.OpenReadStream())
        using (var memoria = new MemoryStream((int)Math.Min(arquivo.Length, TamanhoMaximoBytes)))
        {
            // IFormFile.OpenReadStream não possui overload com limite (diferente de
            // IBrowserFile). Aplicamos o limite durante a leitura para não confiar
            // apenas no tamanho informado pelo multipart.
            var buffer = new byte[81_920];
            while (true)
            {
                var lidos = await entrada.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
                if (lidos == 0) break;
                if (memoria.Length + lidos > TamanhoMaximoBytes)
                    return (false, "A imagem deve ter no máximo 5 MB.");
                await memoria.WriteAsync(buffer.AsMemory(0, lidos), cancellationToken);
            }
            conteudo = memoria.ToArray();
        }

        if (!TentarValidarWebp(conteudo, out var mensagemValidacao))
            return (false, mensagemValidacao);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var produto = await db.ProdutoComercial.FirstOrDefaultAsync(x => x.Id == produtoId, cancellationToken);
        if (produto is null)
            return (false, "Produto comercial não encontrado.");

        var diretorio = Diretorio;
        var nome = $"produto-{produtoId}-{Guid.NewGuid():N}.webp";
        var destino = Path.Combine(diretorio, nome);
        var temporario = destino + ".tmp";

        try
        {
            Directory.CreateDirectory(diretorio);
            await using (var saida = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             81920, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await saida.WriteAsync(conteudo, cancellationToken);
                await saida.FlushAsync(cancellationToken);
            }

            File.Move(temporario, destino);
            var fotoAnterior = produto.Foto;
            produto.Foto = $"{PrefixoPublico}{nome}";
            produto.DataAtualizacaoUtc = DateTime.UtcNow;
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch
            {
                ExcluirArquivoGerado(destino);
                throw;
            }

            ExcluirFotoLocal(fotoAnterior);
            return (true, "Foto WEBP atualizada com sucesso.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            ExcluirArquivoGerado(destino);
            return (false, "Não foi possível salvar a imagem. Tente novamente.");
        }
        finally
        {
            ExcluirArquivoGerado(temporario);
        }
    }

    public async Task<(bool Sucesso, string Mensagem)> RemoverAsync(
        int produtoId, CancellationToken cancellationToken = default)
    {
        if (produtoId <= 0) return (false, "Produto inválido.");
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var produto = await db.ProdutoComercial.FirstOrDefaultAsync(x => x.Id == produtoId, cancellationToken);
        if (produto is null) return (false, "Produto comercial não encontrado.");

        var anterior = produto.Foto;
        produto.Foto = string.Empty;
        produto.DataAtualizacaoUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        ExcluirFotoLocal(anterior);
        return (true, "Foto removida com sucesso.");
    }

    private static bool TentarValidarWebp(byte[] dados, out string mensagem)
    {
        mensagem = "O conteúdo enviado não é um WEBP válido.";
        // RIFF header (12 bytes) + pelo menos um chunk.
        if (dados.Length < 20 || !TemAssinatura(dados, 0, "RIFF") || !TemAssinatura(dados, 8, "WEBP"))
            return false;

        var tamanhoRiff = BinaryPrimitives.ReadUInt32LittleEndian(dados.AsSpan(4, 4));
        if (tamanhoRiff != dados.Length - 8)
            return false;

        int? largura = null;
        int? altura = null;
        var encontrouImagem = false;
        var encontrouVp8x = false;
        var offset = 12;

        while (offset < dados.Length)
        {
            if (dados.Length - offset < 8) return false;
            var tipo = System.Text.Encoding.ASCII.GetString(dados, offset, 4);
            var tamanho = BinaryPrimitives.ReadUInt32LittleEndian(dados.AsSpan(offset + 4, 4));
            var inicio = offset + 8;
            if (tamanho > int.MaxValue || tamanho > (uint)(dados.Length - inicio)) return false;
            var comprimento = (int)tamanho;

            if (tipo is "ANIM" or "ANMF")
            {
                mensagem = "Imagens animadas não são aceitas. Envie um WEBP estático.";
                return false;
            }

            switch (tipo)
            {
                case "VP8X":
                    if (encontrouVp8x || comprimento != 10) return false;
                    encontrouVp8x = true;
                    var flags = dados[inicio];
                    if ((flags & 0x02) != 0)
                    {
                        mensagem = "Imagens animadas não são aceitas. Envie um WEBP estático.";
                        return false;
                    }
                    largura = 1 + LerUInt24LittleEndian(dados.AsSpan(inicio + 4, 3));
                    altura = 1 + LerUInt24LittleEndian(dados.AsSpan(inicio + 7, 3));
                    break;

                case "VP8 ":
                    if (encontrouImagem || comprimento < 10) return false;
                    // Cabeçalho de keyframe VP8: start code 9D 01 2A e dimensões de 14 bits.
                    if (dados[inicio + 3] != 0x9D || dados[inicio + 4] != 0x01 || dados[inicio + 5] != 0x2A)
                        return false;
                    largura ??= BinaryPrimitives.ReadUInt16LittleEndian(dados.AsSpan(inicio + 6, 2)) & 0x3FFF;
                    altura ??= BinaryPrimitives.ReadUInt16LittleEndian(dados.AsSpan(inicio + 8, 2)) & 0x3FFF;
                    encontrouImagem = true;
                    break;

                case "VP8L":
                    if (encontrouImagem || comprimento < 5 || dados[inicio] != 0x2F) return false;
                    var b1 = dados[inicio + 1];
                    var b2 = dados[inicio + 2];
                    var b3 = dados[inicio + 3];
                    var b4 = dados[inicio + 4];
                    var larguraLossless = 1 + b1 + ((b2 & 0x3F) << 8);
                    var alturaLossless = 1 + ((b2 >> 6) | (b3 << 2) | ((b4 & 0x0F) << 10));
                    largura ??= larguraLossless;
                    altura ??= alturaLossless;
                    encontrouImagem = true;
                    break;
            }

            var proximo = (long)inicio + comprimento + (comprimento & 1);
            if (proximo > dados.Length) return false;
            offset = (int)proximo;
        }

        if (offset != dados.Length || !encontrouImagem || largura is null || altura is null ||
            largura.Value < 1 || altura.Value < 1 || largura.Value > DimensaoMaxima || altura.Value > DimensaoMaxima ||
            (long)largura.Value * altura.Value > PixelsMaximos)
        {
            mensagem = "A imagem excede as dimensões permitidas ou não contém uma imagem WEBP estática válida (máximo 6000 × 6000 e 24 megapixels).";
            return false;
        }

        mensagem = string.Empty;
        return true;
    }

    private static int LerUInt24LittleEndian(ReadOnlySpan<byte> bytes) =>
        bytes[0] | (bytes[1] << 8) | (bytes[2] << 16);

    private static bool TemAssinatura(byte[] dados, int offset, string assinatura) =>
        dados.AsSpan(offset, assinatura.Length).SequenceEqual(System.Text.Encoding.ASCII.GetBytes(assinatura));

    private void ExcluirFotoLocal(string? caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho) || !caminho.StartsWith(PrefixoPublico, StringComparison.Ordinal))
            return;

        var nome = caminho[PrefixoPublico.Length..];
        if (string.IsNullOrWhiteSpace(nome) || nome != Path.GetFileName(nome) ||
            !nome.StartsWith("produto-", StringComparison.Ordinal) ||
            !nome.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
            return;

        var raiz = Path.GetFullPath(Diretorio) + Path.DirectorySeparatorChar;
        var arquivo = Path.GetFullPath(Path.Combine(Diretorio, nome));
        if (arquivo.StartsWith(raiz, StringComparison.Ordinal) && File.Exists(arquivo))
        {
            try { File.Delete(arquivo); }
            catch (IOException) { /* A remoção física pode ser repetida sem afetar o cadastro. */ }
            catch (UnauthorizedAccessException) { /* Não expõe caminhos nem detalhes ao cliente. */ }
        }
    }

    private static void ExcluirArquivoGerado(string caminho)
    {
        try { if (File.Exists(caminho)) File.Delete(caminho); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
