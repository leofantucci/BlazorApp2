# Reorganização da Gestão Infinity

## Decisões de UX
- Início como dashboard operacional.
- Cadastros acessados por listas centralizadas.
- Preservar a identidade visual atual em azul-marinho e ciano.
- Preservar as rotas e os fluxos existentes durante a reorganização.

## Implementado nesta etapa

### Navegação
- Menu lateral dividido em Principal, Operação, Gestão e Administração.
- Vendas: listagem, nova venda e pedidos da loja.
- Produtos: produtos finais, peças, embalagens e produtos comerciais.
- Estoque: posição, matérias-primas, movimentações, histórico e estoque comercial.
- Produção: impressoras, calculadora e Craft.
- Cadastros: clientes, fornecedores, matérias-primas, peças, embalagens, impressoras e funcionários.
- Gestão: financeiro e e-commerce.
- Placas NFC: painel, QR Code e Super Placas.
- Administração: usuários, auditoria e limpeza do banco.
- Links administrativos condicionados aos mesmos papéis previstos nas páginas de destino.

### Dashboard inicial
- Contagem de vendas, produtos, clientes e itens sem saldo.
- Resumo de peças, matérias-primas, embalagens, impressoras e fornecedores.
- Gráfico de valor bruto registrado nos últimos sete dias, visível somente para admin e gerente.
- Últimas cinco vendas.
- Ações rápidas para venda e cliente; cadastro de produto e movimentação de estoque somente para admin e gerente.
- Valores apresentados como valor bruto registrado, sem confundir faturamento, recebimento e lucro.

### Visual
- Reutiliza os tokens e a paleta existentes.
- Componentes responsivos para desktop, tablet e celular.
- Não substitui o CSS global nem remove os estilos anteriores.

## Rotas e compatibilidade
As páginas antigas e suas rotas foram mantidas. O novo menu aponta diretamente para as listas e ferramentas já existentes. Rotas como `/visao-geral`, `/produtos`, `/estoque`, `/vendas` e `/ecommerce` continuam disponíveis para compatibilidade e acesso aos fluxos legados.

## Próxima etapa recomendada
1. Evoluir as tabelas de cadastros para busca, filtros, paginação e ações por registro, sem duplicar regras de negócio.
2. Padronizar formulários de cadastro/edição e confirmações de exclusão.
3. Completar indicadores de pedidos comerciais consultando os status reais do banco.
4. Revisar cada autorização de menu versus autorização de rota.
5. Testar visualmente em desktop, tablet e celular.
6. Executar `dotnet restore`, `dotnet build BlazorApp2.sln` e `dotnet test BlazorApp2.sln` com o .NET 10 SDK.

## Pendências pré-publicação já documentadas no projeto
- Testar o ciclo de pagamentos e webhooks Asaas em Sandbox, incluindo reenvios e estornos.
- Completar o fluxo de reembolso.
- Implementar recuperação de senha e confirmação de e-mail.
- Concluir o processo de privacidade/LGPD, incluindo exclusão ou anonimização com retenção legal.
- Proteger criptograficamente as chaves de Data Protection em repouso e testar persistência após deploy.
- Validar proxy confiável, TLS, backup e restauração do PostgreSQL.
- Validar permissões e isolamento entre empresas.
- Preencher os dados reais do controlador e obter revisão jurídica dos documentos aplicáveis.

## Limitações desta entrega
- Não foi possível compilar nem executar testes automatizados porque o ambiente de edição não possui o .NET SDK.
- O gráfico usa vendas comerciais registradas no módulo interno (`Venda`); não representa pagamentos confirmados da loja online.
- As tabelas existentes ainda usam os fluxos de edição/remoção legados; a consolidação de ações por linha fica para a próxima etapa, para não alterar de forma arriscada os fluxos de CRUD nesta primeira reorganização.
