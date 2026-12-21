# Aceite do cliente: índice geral

Guia para o cliente validar o AST Comercial antes de usar no dia a dia. Os cenários estão em 5 documentos, um por
área, com passos, resultado esperado e a indicação de qual teste automatizado cobre cada um.

Versão: dezembro de 2026. Fonte da verdade do andamento: `docs/resumo-fases.md`. Para continuar o desenvolvimento,
`docs/handoff/HANDOFF.md`.

## 1. Os documentos

| # | Documento | Prefixo | Cenários | Conteúdo |
|---|---|---|---|---|
| 1 | `01-comercial.md` | `COM-` | 35 | Negócios, funis, clientes e contatos, atividades, Resumo, metas, relatórios |
| 2 | `02-propostas-aprovacoes.md` | `PRO-` | 34 | Propostas e documentos, aprovações, assinatura eletrônica |
| 3 | `03-campos-formularios-produtos.md` | `CAM-` | 35 | Campos, formulários, formulários externos, produtos e kits |
| 4 | `04-automacoes-integracoes.md` | `AUT-` | 35 | Automações, etiquetas, integrações, importação |
| 5 | `05-seguranca-administracao.md` | `ADM-` | 35 | Login, senha e MFA, perfis e módulos, usuários, conta, suporte |

Total: **174 cenários**. Cada documento tem as mesmas seções: visão geral, o que foi entregue, configuração de
produção, roteiro, matriz de cobertura, lacunas e testes adicionados, pendências.

## 2. Como conduzir a homologação

1. **Ambiente:** use um ambiente de teste com cópia dos dados, nunca a produção. Logins de demonstração:
   administrador `admin@astcomercial.com` / `admin123`; vendedores `carlos@`, `wania@`, `rafael@`, `juliana@`
   `astcomercial.com` / `Demo@2026!`. Em desenvolvimento, os e-mails caem no Mailpit (`http://localhost:8025`).
2. **Ordem sugerida:** `05` (entrar, permissões, módulos) → `03` (campos e formulários, que as outras áreas usam)
   → `01` (o dia a dia comercial) → `02` (propostas e assinatura) → `04` (automações e integrações).
3. **Registro:** para cada cenário, marque Aprovado, Reprovado ou Não se aplica, com a data e o nome de quem
   validou. Cenário reprovado vira um item com o ID (ex.: `PRO-12`), o que aconteceu e o que era esperado.
4. **Perfis:** repita os cenários de permissão (recusa) com um vendedor, não só com o administrador.
5. **Cenários "manual":** dependem de conta externa ou de horário real. O passo a passo está no próprio cenário.

## 3. Cenários que dependem de conta ou serviço externo

| Serviço | Cenários | O que o cliente precisa ter |
|---|---|---|
| Clicksign (assinatura) | `PRO-30` a `PRO-33` | Conta e token do ambiente de teste |
| D4Sign (assinatura) | `PRO-30` a `PRO-33` | Conta, token, cryptKey e cofre de teste |
| RD Station Marketing | `AUT-26` | Conta com webhook de conversão |
| Zapier, Make ou n8n | `AUT-28`, `AUT-31` | Conta com um zap/cenário de teste |
| Google Agenda ou Outlook | `AUT-32` | Conta para assinar o calendário `.ics` |
| BrasilAPI (CNPJ) | `AUT-34` | Internet; é serviço público |
| Ploomes | `AUT-35` | API Key da Ploomes (importa só a definição de campos) |
| E-mail real | `PRO-13`, `PRO-27`, `AUT-21` | SMTP configurado (`Email:Smtp`) |

## 4. Decisões que o cliente precisa tomar

Pontos em que o sistema faz uma coisa e o cliente pode esperar outra. Cada um está detalhado no documento da área.

| # | Assunto | Situação atual | Documento |
|---|---|---|---|
| 1 | Tokens após trocar a senha ou sair | Só o token de renovação é revogado. O token de acesso já emitido vale até 60 minutos. Inativar o usuário corta na hora. | `05` |
| 2 | "Esqueci minha senha" | Não existe. O administrador redefine. | `05` |
| 3 | Chave do token de acesso (`Jwt:Chave`) | O `appsettings.json` traz uma chave de exemplo. **Trocar em produção.** | `05` |
| 4 | Líder de equipe | O papel de líder não dá nenhuma permissão. | `05` |
| 5 | Menu "Registro de alterações" | Abre a lista de atividades. A auditoria fica na aba Histórico de cada registro. | `05` |
| 6 | Kits de produto (8.3) | O cálculo e a escolha das partes funcionam, mas a montagem do kit só existe pela API (`PUT odata/Produtos@Kit({id})`). Falta a tela. | `03` |
| 7 | Produto | Nome vazio e preço negativo só são barrados na tela, não no servidor. Excluir grupo não olha os produtos. | `03` |
| 8 | Largura do campo | A tela aceita 1 a 3 colunas (a paridade cita 1 a 4). | `03` |
| 9 | Metas da empresa | O realizado conta o que **quem consulta** enxerga. O mesmo meta da empresa mostra números diferentes para o admin e para um vendedor com escopo "próprios". | `01` |
| 10 | Resumo (briefing) | Só aparece com o módulo Ast ligado, embora o briefing não use IA. | `01` |
| 11 | Aceite da proposta | O servidor aceita sem a assinatura desenhada; só a tela do link a exige. | `02` |
| 12 | Tipos de regra de aprovação | Bloqueio e Controle de alçada se comportam igual. Alerta não tem efeito. | `02` |
| 13 | Assinatura eletrônica | A D4Sign não detecta recusa de signatário. DocuSign não existe. | `02` |
| 14 | Importação por vendedor | O perfil Vendedor padrão não vê nem usa Importação, além da permissão geral "Importar planilhas". | `04` |
| 15 | "Importar da Ploomes" | Importa só a definição de campos (não clientes nem negócios), no navegador. | `04` |
| 16 | Integrações e aplicativos | A tela só lista. Criar integração, fluxo e mapeamento é pela API. | `04` |
| 17 | Gatilho "Campo alterado" | Não existe (nem "Mudou para/Mudou de"). | `04` |
| 18 | Auditoria de campos | Alterar o cadastro de um campo aparece no histórico do registro com o mesmo número. Correção exige um valor próprio para campo. | `HANDOFF` |

## 5. Bugs encontrados e corrigidos durante a revisão de cobertura

1. **Webhook de entrada de Integrações** nunca processava nada (a chamada anônima ficava sem empresa e os filtros
   escondiam os dados). Agora assume a empresa da integração.
2. **"Automações em execução"** mostrava o gatilho errado ("Periodicamente" aparecia como "Etiqueta removida").
3. **Pedido a partir de um Documento** (contrato, termo) era aceito pelo servidor; só a tela escondia o botão.
   Agora responde 422 "Um documento não gera pedido.".
4. **Duas revisões da mesma proposta ao mesmo tempo** podiam ser criadas (o teste falhava de vez em quando, sob
   carga). Agora a revisão trava o número da proposta no banco e confere de novo se a origem ainda é a atual.

## 6. Cobertura automatizada

Camadas: **integração** (API real com PostgreSQL), **vitest** (lógica do front) e **e2e** (Playwright, fluxos de
tela). A tabela por cenário está em cada documento (seção "Matriz de cobertura").

Os totais atuais e o resultado da última execução estão na seção 7. Cenários que continuam parcialmente manuais
(arrastar e soltar, desenho de assinatura, upload de arquivo, escolha das partes do kit, e-mail em caixa real)
estão listados na seção "Lacunas" de cada documento, com o motivo.

## 7. Resultado da última execução (21/12/2026)

| Camada | Antes da revisão | Depois | Situação |
|---|---|---|---|
| Integração (API + PostgreSQL) | 993 | 1.090 | todos passam |
| Vitest (front) | 182 | 217 | todos passam |
| E2E (Playwright, Edge) | 89 | 104 | ver `docs/resumo-fases.md` |

Testes novos por área: comercial 28 de integração, 12 vitest e 3 e2e; propostas 15, 8 e 3; campos 5, 5 e 3;
automações 25, 4 e 3; administração 24, 6 e 3. Arquivos: `tests/AST.Comercial.Tests/Integracao/Aceite*Tests.cs`,
`AST.Comercial.Web/src/**/__tests__/aceite*.spec.ts` (e outros listados nos documentos) e
`AST.Comercial.Web/e2e/aceite-*.e2e.ts`.

Na integração, os 15 e2e novos foram rodados pela primeira vez. Cinco precisaram de ajuste no próprio teste
(formato de resposta das rotas personalizadas, nome do botão com ícone, título repetido, texto com acento
escapado, link duplicado); nenhum revelou defeito do sistema. O `e2e/apoio.ts` ganhou o helper `lista()`.
