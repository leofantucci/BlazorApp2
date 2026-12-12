# Implementação inicial de empresas — Infinity Soluções

## O que foi incluído

- Entidade `Empresa` cadastrada no modelo do Entity Framework.
- Entidade `UsuarioEmpresa` para relacionar uma conta a uma ou mais empresas, com papel e status específicos por vínculo.
- Migração `20261211090000_EmpresasEUsuariosEmpresa` que cria as tabelas e cadastra `Infinity Soluções` como empresa inicial.
- A migração associa os usuários internos já existentes à Infinity Soluções, preservando os cadastros e o histórico atuais. Usuários comerciais não são vinculados por essa migração.
- Novos usuários internos criados pelo fluxo atual são vinculados à empresa do gerente/admin que os cadastrou (ou à Infinity Soluções como fallback).
- Página `/empresa` para gerente/admin editar os dados cadastrais da empresa vinculada.
- Atalho **Empresa > Dados da empresa** no menu lateral, visível apenas para `admin` e `gerente`.
- A gravação valida no servidor o vínculo ativo e o papel de gerente/admin; não depende apenas da visibilidade do menu.

## Migração

O projeto executa `Database.Migrate()` no fluxo de inicialização existente. Ao iniciar com o banco configurado, a nova migração será aplicada automaticamente. Faça backup do banco antes da primeira inicialização com esta versão.

## Limite importante desta etapa

Esta alteração estabelece o cadastro da empresa, o vínculo usuário-empresa e a edição dos dados da empresa. Ela **ainda não implementa o isolamento multiempresa de todas as tabelas operacionais** (clientes, produtos, peças, estoque, produção, vendas internas etc.) nem uma tela de alternância entre empresas. Portanto, não cadastre uma segunda empresa para uso operacional até que essa etapa de isolamento seja implementada e testada. A estrutura `UsuarioEmpresa` já permite evoluir para múltiplos vínculos sem colocar um único `EmpresaId` fixo em `Usuario`.

A parte de e-commerce/venda comercial não foi integrada a esta funcionalidade.
