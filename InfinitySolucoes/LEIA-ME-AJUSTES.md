# Infinity Soluções — ajustes

## O que foi alterado
- Removido o menu lateral e a barra superior padrão do template Blazor no `MainLayout.razor`.
- Mantido o aviso de erro do Blazor, com estilo próprio.
- Definido o idioma do documento como `pt-BR`.
- Adicionadas as fontes Manrope e Sora utilizadas pela identidade visual.
- Adicionados ajustes globais para a página ocupar toda a largura da janela.
- Adicionado Dockerfile próprio para este projeto .NET 10.

As páginas, imagens, rotas, serviços e demais arquivos existentes foram preservados.

## Executar localmente
Na pasta `InfinitySolucoes`:

```bash
dotnet restore
dotnet run
```

## Executar com Docker
Na pasta `InfinitySolucoes`:

```bash
docker build -t infinity-solucoes .
docker run --rm -p 8080:8080 infinity-solucoes
```

Acesse `http://localhost:8080`.
