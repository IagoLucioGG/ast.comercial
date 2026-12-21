# Paridade de configuração com a Ploomes: to-do

Levantamento de 07/12/2026. Compara o que a Ploomes deixa configurar (templates, traduções e API em
`mapeamento/fontes`) com o que o AST Comercial tem hoje (backend e painéis de Configurações).

**Legenda**
- Situação: ✅ temos e funciona · 🟡 parcial (existe, mas incompleto ou só gravado) · ❌ falta
- Prioridade: **P1** necessário para trocar a Ploomes no dia a dia · **P2** importante · **P3** acabamento
- Tamanho: P (até 1 dia) · M (alguns dias) · G (uma semana ou mais)
- Fonte Ploomes: arquivo em `mapeamento/fontes` onde o item aparece. `[?]` = não confirmado nas fontes.

O que já temos e a Ploomes não tem (manter): regras de ganho por funil (exigir contato, produtos e dados
do cliente), exigir motivo da perda, saúde do negócio, checklist que bloqueia avanço e ganho, Ast (IA).

---

## 1. Funis e etapas

Fonte: `templates-ptbr/app/Submodules/Pipeline/pipelinesWrapper/pipelinePage/pipelinePage.component.html`,
`i18n/pt-BR.json` (bloco do funil, linhas ~7770-7850), `openapi.json` (`/Deals@Pipelines`, linha ~4535).

| # | Item | Situação | Prio | Tam |
|---|---|---|---|---|
| 1.1 | Nome, descrição, ordem, arquivar funil | ✅ | | |
| 1.2 | Criar, renomear, excluir e reordenar etapas | ✅ (reordena com setas; Ploomes arrasta) | P3 | P |
| 1.3 | Proibido voltar de etapa (`ForbiddenStageReturn`) | ✅ | | |
| 1.4 | Passagem por todas as etapas obrigatória (`MustPassAllStages`) | ✅ | | |
| 1.5 | **Quem pode ver o funil**: usuários, equipes e perfis (`AllowedUsers`, `AllowedTeams`) | ✅ (lista vazia = todos; admin sempre vê; responsável e colaboradores continuam vendo o negócio) | P1 | M |
| 1.6 | **Ganhar só na última etapa** (`WinDealOnLastStage`) | ✅ (aparece como pendência no modal de ganhar) | P1 | P |
| 1.7 | Pode ganhar / pode perder negócios neste funil (`MayWinDeals`, `MayLoseDeals`) | ✅ (opções no funil; o servidor recusa ganhar/perder, inclusive pelas automações) | P2 | P |
| 1.8 | Para quais funis o negócio pode ser remanejado (todos, nenhum, lista) | ✅ (tela "Mover para outro funil" no negócio + permissão de perfil "Remanejar para outro funil") | P1 | P |
| 1.9 | **Motivos de perda por funil** (`LossReasons` do funil) | ✅ ("Vale para os funis"; sem funil marcado vale para todos) | P1 | P |
| 1.10 | **Status do negócio por funil** (andamento: atualizado por registro de interação, campo ou botão) | ✅ (status de andamento por funil, com ordem e padrão; o servidor recusa status fora do funil e troca para o padrão ao remanejar; mudança por interação ou campo só via automação) | P2 | M |
| 1.11 | **Formulário de novo negócio e formulário mini por funil** (`FormId`, `QuickFormId`) | ✅ (formulário do negócio na aba Dados e formulário rápido no "Novo negócio", escolhidos no editor do funil) | P1 | M |
| 1.12 | Pode gerar propostas, vendas e documentos neste funil (`MayCreateQuotes/Orders/Documents`) | ✅ (só propostas: o servidor recusa proposta ligada a negócio do funil; venda e documento não existem) | P2 | P |
| 1.13 | Limitar modelos de proposta, venda e documento por funil, com modelo padrão | ✅ (modelos por equipe e por funil, com padrão por funil e por tipo: proposta e documento; venda depende de Pedidos) | P2 | M |
| 1.14 | Visualizações disponíveis no funil: tabela e/ou kanban (`EnableTableViewMode`, `EnableFunnelViewMode`) | ✅ (Kanban e/ou Tabela; ao menos uma) | P3 | P |
| 1.15 | Pode mesclar negócios deste funil | ✅ ("Pode mesclar negócios deste funil"; funis diferentes não se mesclam) | P2 | G |
| 1.16 | Destacar negócios com última atualização não lida | ✅ (opção no funil; ponto no card e na tabela e filtro "Com novidades" quando outra pessoa ou automação mexeu depois da última abertura) | P3 | M |
| 1.17 | Automações por etapa (atalho "Configurar automações" na etapa) | ✅ (filtro pela etapa no "Etapa mudou" e atalho "Configurar automações" em cada etapa) | P2 | P |
| 1.18 | Executar automações do funil com o usuário de automação | ✅ (opção no funil; alterações das automações saem como "Usuário de automação") | P3 | P |
| 1.19 | **Checklist que exige campos preenchidos para avançar** (itens ligados a campos) | ✅ (item pode ser ligado a um campo do negócio, do sistema ou personalizado: conclui sozinho quando o campo é preenchido e segura avançar e ganhar) | P1 | M |
| 1.20 | Nova venda ao ganhar / criar venda automaticamente ao ganhar | ❌ (Pedidos pausado; hoje a venda vai ao ERP) | P3 | M |
| 1.21 | Nomenclatura do funil: nome da unidade no singular, plural e gênero ("Oportunidade", "Projeto"...) | ✅ (singular, plural e gênero por funil; textos da tela de negócios, detalhe, modais e botão do topo; o menu continua "Negócios") | P3 | M |
| 1.22 | Ícone e cor do funil | ✅ (ícone e cor no seletor, no editor e no cabeçalho do negócio) | P3 | P |
| 1.23 | Cor e verbo dos botões de ganhar e perder ("Fechar", "Cancelar"...) | ✅ (texto e cor de Ganhar/Perder por funil; os status Ganho/Perdido não mudam) | P3 | P |
| 1.24 | Abrir janela do produto ao adicioná-lo; tela cheia para proposta, venda e documento | ✅ (janela do item ao adicionar produto; proposta em tela cheia) | P3 | P |
| 1.25 | Prazo da etapa (`DiasParaExpirar`) gerando alerta ou automação "Vencido" | ✅ (`Negocio.EtapaDesde`; "N dias na etapa" e prazo vencido no card e no cabeçalho; gatilho "Vencido" uma vez por entrada na etapa) | P2 | P |

## 2. Campos personalizados e formulários

Fonte: `templates-ptbr/app/Modules/FormConfig/FieldConfig/fieldConfig.directive.html`,
`analise/02-mapeamento-ploomes.md` §4 e §6.

| # | Item | Situação | Prio | Tam |
|---|---|---|---|---|
| 2.1 | Criar campo por entidade, com tipo, título, valor padrão, ordem | ✅ | | |
| 2.2 | Opções de lista; mínimo/máximo; tamanho | ✅ (opções editáveis no cadastro do campo, com ordem) | | |
| 2.3 | **Campo obrigatório aplicado ao salvar** | ✅ (personalizados: o servidor exige também os que a tela não enviou; do sistema: exigido ao criar e ao apagar o valor; formulário de cadastro confere antes de gravar; integração fica fora) | P1 | M |
| 2.4 | **Fórmulas executadas**: preenchimento, obrigatoriedade, edição (bloqueio) e visualização por fórmula | ✅ (JavaScript isolado no servidor; cálculo gravado ao salvar; condicionais na aba Dados e na gravação dos personalizados) | P1 | G |
| 2.5 | **Regras de campo** (`RegraCampo`: mostrar, esconder, obrigar, bloquear, definir valor) executadas | ✅ (mostrar, esconder, obrigar, opcional, bloquear e liberar pelo valor de outro campo ou por fórmula, avaliadas no estado do campo e ao gravar; tela no editor do campo. "Definir valor" fica com a fórmula de cálculo) | P1 | M |
| 2.6 | **Permissão por campo**: quem é afetado pela obrigatoriedade, quem pode editar, quem pode ver (usuários, equipes, perfis) | ✅ (visível para, editável por e obrigatório para; o servidor aplica nos personalizados; nos do sistema, editar e obrigatório) | P1 | M |
| 2.7 | **Formulários renderizados nas telas** (seções, ordem, largura) para cliente, contato, negócio, produto | ✅ (aba Dados de cliente e negócio e "Novo cliente" seguem o formulário: seções, ordem, rótulos, largura, campos personalizados e ocultos; cadastros de contato, produto, atividade e proposta mostram os campos do formulário além dos fixos, com obrigatório, ocultar e bloquear) | P1 | M |
| 2.8 | Seção de formulário com permissão de visualização | ✅ ("Visível para" na seção; o servidor esconde o valor quando o campo só aparece em seções ocultas) | P2 | P |
| 2.9 | **MultiLista** preenchível | ✅ (tipo "Lista de múltipla escolha"; listas marcadas como múltiplas foram convertidas; fórmulas recebem a lista de nomes) | P1 | P |
| 2.10 | Campo múltiplo (vários valores no mesmo campo) | ✅ (texto, e-mail, telefone, número e anexo; cada valor validado; até 50) | P2 | M |
| 2.11 | Campo chave (valor único, base para duplicidade) | ✅ ("Valor único" em campo personalizado; comparação normalizada; recusa ligar com repetidos; sem índice no banco) | P2 | M |
| 2.12 | Tipo **referência a outra entidade** (cliente, contato, usuário, produto) | ✅ (cliente, contato, negócio, produto e usuário; busca no cadastro e mostra o nome; só registros da empresa) | P1 | M |
| 2.13 | Tipo **anexo/arquivo** | ✅ (tipo real conferido, executáveis bloqueados, download com permissão; produção precisa de `Arquivos:Pasta`) | P2 | M |
| 2.14 | Tipo **acumulador** (soma/contagem de outra entidade com filtro) | ❌ | P2 | G |
| 2.15 | Tipos duração, cor, data relativa, consentimento, assinatura | ✅ (Duração, Cor, Data relativa, Consentimento com histórico, Assinatura desenhada) | P3 | M |
| 2.16 | Limitar itens listados por filtro simples ou por fórmula (em listas e referências) | ✅ (condições simples ou fórmula com `$item` e `$registro`; conferido no servidor ao gravar) | P2 | M |
| 2.17 | Máscara aplicada no preenchimento | ✅ (`9`/`#` dígito, `A` letra, `*` qualquer; aplicada ao digitar e validada no servidor) | P2 | P |
| 2.18 | Largura em colunas (1 a 4) e "campo de duas colunas" | ✅ (aplicada em todos os formulários; uma coluna no celular) | P3 | P |
| 2.19 | Texto informativo do campo (dica) exibido na tela | ✅ (dica abaixo do controle, também na criação e nos personalizados da aba Dados) | P3 | P |
| 2.20 | Opções pré-cadastradas (listas de opções reutilizáveis entre campos) | ✅ (listas de opções compartilhadas; opção em uso é inativada, não apagada) | P2 | M |
| 2.21 | Campo de produto ligado a um grupo de produtos; campo usável como filtro de produto | ✅ (referência a Produto limitada a grupos; campo de produto "Usar como filtro de produto") | P2 | P |
| 2.22 | Marcar como dado de pessoa física (LGPD) | ✅ (marca "dado pessoal"; exportar e anonimizar cliente PF e contato; auditoria mascarada para não admin) | P3 | P |
| 2.23 | Exibir booleano como interruptor | ✅ (`UiSwitch` com role="switch") | P3 | P |
| 2.24 | Título do campo em outros idiomas | ✅ (título do campo em en-US e es, conforme o idioma da conta) | P3 | M |

## 3. Usuários, equipes, perfis e permissões

Fonte: `templates-ptbr/app/Modules/Administration/Users/Profiles/*` (perfil com 15 abas de módulo),
`.../ModulesOptions/dealsModuleOptions.directive.html`, `.../otherModuleOptions.directive.html`.

| # | Item | Situação | Prio | Tam |
|---|---|---|---|---|
| 3.1 | Usuários, equipes (líder e membro), cargos, departamentos | ✅ | | |
| 3.2 | **Perfis personalizados**: criar, renomear, excluir transferindo os usuários | ✅ (criar do zero ou duplicando, renomear, excluir com transferência) | P1 | M |
| 3.3 | **Escopo por ação**: o que pode ver, editar e excluir, cada um com Todos / responsável+equipe / responsável / Nenhum | ✅ (editar/excluir limitados ao escopo de ver; "Nenhum" = ação desmarcada) | P1 | M |
| 3.4 | **Escopo aplicado em todas as entidades** (clientes, contatos, propostas, pedidos) | 🟡 (negócios, atividades, clientes, contatos e propostas; falta pedidos) | P1 | M |
| 3.5 | **Colaboradores** no negócio e no cliente ("sob sua responsabilidade ou colaboração") | ✅ (ver, editar e excluir; contatos seguem os colaboradores do cliente) | P1 | M |
| 3.6 | Incluir clientes e contatos quando estão em negócios de membros da equipe | ✅ (opção do perfil: o escopo Equipe inclui clientes e contatos de negócios da equipe; Próprios não muda) | P2 | P |
| 3.7 | Permissões de ação: pode ganhar/perder, pode reabrir, pode mesclar, pode criar | ✅ (ganhar/perder, reabrir, remanejar e mesclar; "Mesclar" por entidade, padrão igual a "Excluir") | P1 | P |
| 3.8 | Permissões gerais: criar abas e alterar colunas, configurar marcadores, exportar (Excel/Power BI), importar planilha, ver atividades de todos | ✅ (exportar, importar, ver atividades de todos, configurar marcadores, criar abas e alterar colunas; exportar é CSV no navegador, barrado pelo cabeçalho `X-Exportacao`) | P2 | P |
| 3.9 | Acesso por módulo (tarefas, e-mails, chat, relatórios...) | ✅ (por perfil: Atividades, Propostas, Pedidos, Produtos, Metas, Relatórios, Aprovações e Ast; menu, rotas e servidor) | P2 | P |
| 3.10 | Usuário: foto, inativar e reativar, lista de inativos, transferir carteira ao inativar | ✅ (inativar/reativar e lista de inativos já existiam; ao inativar, transfere clientes, negócios e atividades abertos e propostas aguardando; falta foto) | P2 | M |
| 3.11 | Campos personalizados em usuário e equipe | ✅ (campos personalizados em usuário e equipe, também em fórmulas e documentos) | P3 | P |
| 3.12 | Acesso do suporte (solicitação e política) | ✅ (liberação temporária pelo admin, somente leitura ou escrita, revogável e auditada; entrada pela chave da plataforma) | P3 | M |
| 3.13 | Histórico de alterações (logs) | ✅ | | |

## 4. Regras de negócio e aprovações

Fonte: `templates/app/Modules/Administration/BusinessRules/businessRulesAdmSlideContent.component.html`.

| # | Item | Situação | Prio | Tam |
|---|---|---|---|---|
| 4.1 | Regra com nome, filtro E/OU, mensagem, ação (aviso, bloqueio, aprovação), níveis de aprovadores | 🟡 (modelo completo) | | |
| 4.2 | **Regras valendo para negócio, venda e documento** | 🟡 (proposta e negócio: regra de negócio com filtros de valor, cliente, responsável, funil, produto e moeda; o negócio só é ganho depois de aprovado e mudar o que a regra olha reabre a aprovação. Faltam venda (pedido) e documento) | P1 | G |
| 4.3 | Notificar aprovadores por e-mail (todos ou alguns) | ✅ (todos ou alguns aprovadores, ao pedir e a cada nível; opcional: avisar quem pediu) | P2 | M |
| 4.4 | Mensagem personalizada com campos do registro | ✅ (mesmas variáveis dos modelos, ex.: `$negocio.Valor`) | P3 | P |
| 4.5 | Duplicar regra | ✅ ("Cópia de …", inativa) | P3 | P |

## 5. Automações

Fonte: `analise/02-mapeamento-ploomes.md` §5, `i18n` (`PIPELINE_AUTOMATION_*`). `[?]` lista completa de ações.

| # | Item | Situação | Prio | Tam |
|---|---|---|---|---|
| 5.1 | Gatilhos por evento, campo alterado e periódico; filtros; impedir cascata; fila | ✅/🟡 | | |
| 5.2 | **Auditar ações**: editar campo, mover etapa, perder com motivo, criar e concluir tarefa, e-mail, marcador, adicionar colaborador | ✅ (todas as ações executam pelas regras do sistema, inclusive Enviar e-mail: enviado só depois do commit, sem reenvio na nova tentativa) | P1 | M |
| 5.3 | Condição por fórmula (hoje recusada pelo serviço) | ✅ (fórmula verdadeiro/falso no filtro, com teste; erro conta como filtro falso) | P2 | M |
| 5.4 | Gatilho "Etiqueta adicionada" com emissor | ✅ ("Etiqueta adicionada" e "Etiqueta removida", com filtro pela etiqueta) | P2 | P |
| 5.5 | Ação WhatsApp e cadência | ❌ | P3 | G |

## 6. Sistema, conta e segurança

Fonte: `templates/app/Modules/Administration/General/systemSettings.component.html`, `administration.html`.

| # | Item | Situação | Prio | Tam |
|---|---|---|---|---|
| 6.1 | Dados da empresa, logo, moedas, vendas integradas ao ERP | ✅ | | |
| 6.2 | **Fuso horário da conta** (hoje Brasília fixo no código) | ✅ (`Empresa.FusoHorario`; fórmulas, documentos, e-mails, Ast e "Periodicamente" no fuso da conta) | P2 | P |
| 6.3 | Idioma da conta; máscara padrão de telefone por país | 🟡 (idioma/região da conta para números, moeda e datas, e máscara de telefone por país; a interface continua em português) | P3 | P |
| 6.4 | **Senha forte obrigatória, expiração, aviso e histórico de senhas** | ✅ (tamanho e tipos de caractere, validade com aviso, histórico; senha vencida bloqueia o servidor até trocar) | P1 | M |
| 6.5 | **Autenticação em dois fatores (MFA)** | ✅ (TOTP com códigos de recuperação, bloqueio por tentativas, "Exigir de todos", admin redefine; sem QR code, só chave e link) | P1 | M |
| 6.6 | Login por SSO (Microsoft) | ⛔ (fora do escopo, por decisão do cliente) | P3 | G |
| 6.7 | Módulos do sistema: ligar e desligar módulos da empresa | ✅ (módulos da empresa em Configurações; valem para todos, inclusive admin; Pedidos segue o ERP) | P2 | M |
| 6.8 | Personalização visual (cores, white label) | ✅ (logo, favicon, cores e nome do sistema no app, nas páginas públicas e nos e-mails; o login continua padrão) | P3 | M |
| 6.9 | Salvar cópia dos e-mails enviados | ✅ (cópia oculta configurável e registro dos e-mails enviados) | P3 | — |

## 7. Cadastros e opções

| # | Item | Situação | Prio | Tam |
|---|---|---|---|---|
| 7.1 | Status de cliente, origens, ramos, portes, motivos de perda, status de negócio | ✅ | | |
| 7.2 | **Tipos de atividade/tarefa configuráveis** | ✅ (cadastro por empresa com nome, ícone, cor, ordem e padrão; usados no formulário, filtros, relatórios e na ação "Criar tarefa") | P1 | M |
| 7.3 | Tipos de registro de interação | ✅ (cadastro com ícone e cor; tipo na timeline, no filtro e na ação de automação) | P2 | M |
| 7.4 | Marcadores por entidade, com descrição | ✅ (descrição e "Vale para"; o servidor recusa etiqueta fora da entidade) | P2 | P |

## 8. Produtos e preços

| # | Item | Situação | Prio | Tam |
|---|---|---|---|---|
| 8.1 | Grupos e famílias de produto | ✅ | | |
| 8.2 | **Listas de preço** | ✅ (em Configurações > Propostas e vendas e na aba de Produtos; lista padrão vigente sugere o preço no negócio) | P1 | P |
| 8.3 | Partes/kits de produto (com grupos "apenas um") | ✅ (kits com grupos "apenas um" e partes opcionais; preço do kit ou soma das partes, com lista de preço; ciclos recusados) | P2 | G |
| 8.4 | Campos de produto por grupo | ✅ ("Vale para os grupos" no campo de produto; obrigatório só no grupo) | P2 | P |

## 9. Propostas, documentos e metas

| # | Item | Situação | Prio | Tam |
|---|---|---|---|---|
| 9.1 | Modelos de documento com seções | ✅ | | |
| 9.2 | Modelos separados por tipo (proposta, venda, documento) e formulário por modelo | ✅ (modelo por tipo, com padrão da empresa e por funil por tipo; formulário de proposta por modelo, obrigatórios no servidor) | P2 | M |
| 9.3 | Assinatura eletrônica (Clicksign, DocuSign, D4Sign) | ✅ (Clicksign e D4Sign, com webhook assinado e consulta periódica; DocuSign não; conferir com conta real) | P3 | G |
| 9.4 | **Meta do mês marcando R$ 0 realizado** com negócios ganhos (bug) | ✅ (negócio sem moeda conta na moeda padrão) | P1 | P |
| 9.5 | Metas flexíveis: qualquer campo, agregação, filtro, cor (hoje 5 métricas fixas) | ✅ (meta personalizada: entidade, contagem/soma/média, campo de data, filtros e cor; as 5 métricas fixas continuam) | P2 | M |

## 10. Abas, visualizações e cards

| # | Item | Situação | Prio | Tam |
|---|---|---|---|---|
| 10.1 | Abas (visões salvas) com filtro, colunas, ordenação, itens por página | ✅ | | |
| 10.2 | **Compartilhar visão com usuários/equipes e travar edição de quem não é dono** | ✅ (abas compartilhadas com usuários e equipes, aplicadas no servidor; "só eu posso alterar" trava edição e exclusão para os demais) | P1 | P |
| 10.3 | Campos exibidos no card do kanban configuráveis | ✅ (até 6 campos do card por funil; o padrão é o card atual) | P3 | M |

## 11. Integrações e captação

| # | Item | Situação | Prio | Tam |
|---|---|---|---|---|
| 11.1 | Integrações por API, usuários de integração, importação CSV e da Ploomes | ✅ | | |
| 11.2 | **Formulários externos** (página pública que cria cliente e negócio, com mapeamento de campos) | ✅ (página pública `/f/{token}`, cria cliente, contato e negócio; limite por IP e por formulário, honeypot, validação no servidor) | P2 | G |
| 11.3 | Deduplicação por usuário de integração | ✅ (opção no usuário de integração: usar cliente/contato existente por CNPJ/CPF ou e-mail) | P3 | M |
| 11.4 | Integrações prontas (Google Agenda, Outlook, RD Station, Zapier) | ✅ (RD Station por webhook, chaves de API e REST hooks com HMAC para Zapier/Make/n8n, agenda .ics para Google e Outlook) | P3 | G |
| 11.5 | Gestão de dados: varredura de duplicados e mesclagem | ✅ (varredura de clientes e contatos e mesclagem de clientes, contatos e negócios; a chave externa do que sai continua apontando para o que fica) | P2 | G |
| 11.6 | Ambiente de testes (sandbox) | ❌ | P3 | G |

---

## Ordem sugerida

**Fase 1: configuração que o vendedor e o gestor sentem todo dia (P1)**
1. Perfis personalizados + escopo por ação + escopo em todas as entidades + permissões de ação (3.2, 3.3, 3.4, 3.7)
2. Colaboradores em negócio e cliente (3.5)
3. Funil: quem pode ver, ganhar só na última etapa, remanejamento, motivos de perda por funil (1.5, 1.6, 1.8, 1.9)
4. Tipos de atividade configuráveis (7.2)
5. Campos: obrigatório aplicado, MultiLista, referência a entidade, permissão por campo (2.3, 2.9, 2.12, 2.6)
6. Formulários renderizados nas telas e formulário por funil (2.7, 1.11)
7. Fórmulas e regras de campo executadas, checklist com campos (2.4, 2.5, 1.19)
8. Listas de preço no admin, visões compartilhadas, bug da meta (8.2, 10.2, 9.4)
9. Regras de negócio e aprovação para negócio e venda (4.2)
10. Senha forte e MFA (6.4, 6.5)
11. Auditoria das ações de automação (5.2)

**Fase 2 (P2)**: status por funil, permissões gerais, opções pré-cadastradas, anexo, acumulador,
campo múltiplo e chave, fuso horário, módulos do sistema, marcadores por entidade, tipos de interação,
kits, metas flexíveis, formulários externos, gestão de duplicados.

**Fase 3 (P3)**: nomenclatura, ícone e cor, botões de ganhar/perder, idioma, SSO, white label,
assinatura eletrônica, sandbox, integrações prontas.

## Lacunas desta varredura

- A lista completa de ações de automação da Ploomes e as configurações de produtos, metas e formulários
  externos foram tiradas do levantamento anterior (`analise/02`), não reconferidas nos templates.
- Do nosso lado, ficaram por confirmar: se as telas de cadastro usam o formulário configurado (2.7),
  se a inativação de usuário funciona (3.10) e quais ações de automação executam de verdade (5.2).
