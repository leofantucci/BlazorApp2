using Microsoft.EntityFrameworkCore;
using Repositorio;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;

namespace BlazorApp2.Services;

/// <summary>
/// Valida, decodifica e regrava imagens comerciais como WEBP, removendo metadados
/// e evitando confiar no nome, extensão ou Content-Type enviados pelo navegador.
/// </summary>
public sealed class ProdutoComercialFotoService(
    IDbContextFactory<MyDBContext> contextFactory,
    IWebHostEnvironment environment,
    IConfiguration configuration)
{
    public const long TamanhoMaximoBytes = 5 * 1024 * 1024;
    private const int DimensaoMaxima = 6000;
    private const long PixelsMaximos = 24_000_000;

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

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var produto = await db.ProdutoComercial.FirstOrDefaultAsync(x => x.Id == produtoId, cancellationToken);
        if (produto is null)
            return (false, "Produto comercial não encontrado.");

        var nome = $"produto-{produtoId}-{Guid.NewGuid():N}.webp";
        var destino = Path.Combine(Diretorio, nome);
        var temporario = destino + ".tmp";

        try
        {
            Directory.CreateDirectory(Diretorio);
            await using (var entrada = arquivo.OpenReadStream())
            {
                var formato = await Image.DetectFormatAsync(entrada, cancellationToken);
                if (!string.Equals(formato.Name, "WEBP", StringComparison.OrdinalIgnoreCase))
                    return (false, "O conteúdo do arquivo não é uma imagem WEBP válida.");

                // Identifica as dimensões antes de decodificar os pixels para limitar
                // imagens com dimensões abusivas e reduzir risco de exaustão de memória.
                entrada.Position = 0;
                var info = await Image.IdentifyAsync(entrada, cancellationToken);
                if (info.Width < 1 || info.Height < 1 ||
                    info.Width > DimensaoMaxima || info.Height > DimensaoMaxima ||
                    (long)info.Width * info.Height > PixelsMaximos)
                    return (false, "A imagem excede as dimensões permitidas (máximo 6000 × 6000 e 24 megapixels).");

                entrada.Position = 0;
                using var imagem = await Image.LoadAsync(entrada, cancellationToken);
                if (imagem.Frames.Count != 1)
                    return (false, "Imagens animadas não são aceitas. Envie um WEBP estático.");

                await using var saida = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await imagem.SaveAsWebpAsync(saida, new WebpEncoder { Quality = 82 }, cancellationToken);
            }

            File.Move(temporario, destino);
            var fotoAnterior = produto.Foto;
            produto.Foto = $"/uploads/produtos/{nome}";
            produto.DataAtualizacaoUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);

            ExcluirFotoLocal(fotoAnterior);
            return (true, "Foto WEBP atualizada com sucesso.");
        }
        catch (UnknownImageFormatException)
        {
            return (false, "O arquivo enviado não é uma imagem válida.");
        }
        catch (InvalidImageContentException)
        {
            return (false, "A imagem WEBP está corrompida ou possui conteúdo inválido.");
        }
        catch (Exception)
        {
            if (File.Exists(destino)) File.Delete(destino);
            return (false, "Não foi possível processar a imagem. Tente novamente.");
        }
        finally
        {
            if (File.Exists(temporario)) File.Delete(temporario);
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

    private void ExcluirFotoLocal(string? caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho) ||
            !caminho.StartsWith("/uploads/produtos/", StringComparison.Ordinal))
            return;

        var nome = caminho["/uploads/produtos/".Length..];
        if (string.IsNullOrWhiteSpace(nome) || nome != Path.GetFileName(nome) ||
            !nome.StartsWith("produto-", StringComparison.Ordinal) ||
            !nome.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
            return;

        var arquivo = Path.GetFullPath(Path.Combine(Diretorio, nome));
        var raiz = Path.GetFullPath(Diretorio) + Path.DirectorySeparatorChar;
        if (arquivo.StartsWith(raiz, StringComparison.Ordinal) && File.Exists(arquivo))
        {
            try { File.Delete(arquivo); }
            catch (IOException) { /* A remoção física pode ser repetida sem afetar o cadastro. */ }
            catch (UnauthorizedAccessException) { /* Não expõe caminhos nem detalhes ao cliente. */ }
        }
    }
}
