# Correções de checkout e PIX — Placas Infinity

## O que foi alterado

- Aumentado o limite de `Pagamento.PixQrCodeBase64` de 12.000 para 100.000 caracteres. A imagem Base64 do QR Code pode ultrapassar o limite anterior e falhar ao persistir no PostgreSQL.
- Adicionada a migration `20261128010000_AumentarLimiteQrCodePix` para alterar a coluna existente sem apagar os dados.
- A resposta do Asaas agora é validada antes de salvar: imagem Base64 válida, payload PIX presente e tamanho dentro do limite.
- A página do pedido aceita tanto Base64 puro quanto uma data URI de imagem.
- O carrinho passa a ser persistido no `localStorage` do navegador, para sobreviver ao POST de login/cadastro e ao retorno para `/comprar`.
- O checkout apresenta uma ação clara para entrar/criar conta. Login e cadastro retornam ao checkout por `returnUrl` local validado no servidor.
- Após a criação do pedido, o carrinho persistido também é limpo.

## Aplicar a migration

Faça backup do PostgreSQL antes de atualizar. Na pasta que contém `BlazorApp2.sln`, configure `DATABASE_URL` para o banco correto e execute:

```bash
dotnet ef database update --project Repositorio --startup-project PlacasInfinity.Web
```

Se `dotnet ef` não estiver instalado:

```bash
dotnet tool install --global dotnet-ef --version 10.0.12
```

Depois:

```bash
dotnet restore BlazorApp2.sln
dotnet build BlazorApp2.sln -c Release
dotnet test BlazorApp2.sln -c Release
```

## Testes manuais recomendados

1. Adicionar produtos ao carrinho e atualizar a página: os itens devem permanecer.
2. Ir ao checkout, escolher entrar ou criar conta e concluir a autenticação: deve voltar a `/comprar` com os mesmos itens.
3. Conferir se os dados existentes da conta são preenchidos no checkout.
4. Criar um pedido de teste no ambiente Sandbox do Asaas.
5. Confirmar que QR Code e PIX Copia e Cola aparecem na página do pedido.
6. Simular pagamento e conferir a atualização pelo webhook.

A migration altera apenas o tamanho da coluna do QR Code; não remove nem recria vendas ou pagamentos.
