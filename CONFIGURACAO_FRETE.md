# Configuração do frete — Placas Infinity

O checkout usa `Loja:FreteFixo`, vinculado em `Program.cs` à classe `LojaOptions`
e lido pelo `LojaService`. O valor é incluído no total do pedido antes da criação
da cobrança PIX.

## Valor inicial incluído neste pacote

O `appsettings.json` contém:

```json
{
  "Loja": {
    "FreteFixo": 15.00
  }
}
```

**R$ 15,00 é apenas um valor inicial de exemplo.** Antes de publicar, altere-o
para a tarifa que sua loja realmente pretende cobrar. Se não deseja cobrar frete,
use `0.00` conscientemente.

## Render (recomendado)

No serviço Web do Render, abra **Environment** e adicione:
- Key: `Loja__FreteFixo`
- Value: `15.00` (substitua pela tarifa real, em reais)

A variável de ambiente sobrescreve o valor do `appsettings.json`. Salve e faça
um novo deploy/restart do serviço.

## Execução local

Altere `Loja:FreteFixo` em `PlacasInfinity.Web/appsettings.json` ou defina:

```bash
export Loja__FreteFixo=15.00
```

## Validação

1. Abra o checkout e confira se o frete aparece no resumo.
2. Confirme que o total é a soma dos produtos mais o frete.
3. Faça primeiro uma compra de teste usando credenciais Sandbox do Asaas.
4. Confira no painel Sandbox se a cobrança foi criada e se o QR Code PIX foi retornado.

O frete desta implementação é fixo para todos os CEPs. Não há cotação automática
por CEP ou transportadora. Para tarifas diferentes por região, será necessário
integrar um serviço de cálculo de frete.
