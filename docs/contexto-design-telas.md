# AST Comercial: contexto de design para redesenho de telas

## Como usar no Gemini
Cole este documento como contexto e peça, por exemplo: "Redesenhe a tela X mantendo a estrutura de funcionalidades descrita, com visual moderno, e entregue HTML/CSS ou um mockup". Anexe também prints das telas atuais.

## 1. O que é o sistema
CRM comercial interno (inspirado na Ploomes), em português do Brasil. Web app (Vue 3 + TypeScript + Vite), uso desktop em primeiro lugar, com tema escuro (padrão) e claro. Usuários: vendedores, gestores e administradores. Ícones: Material Design Icons (`mdi-*`).

Fluxo de negócio: **Cliente → Contatos → Negócio (funil/kanban) → Proposta (com aprovação e link público para aceite do cliente) → Pedido**. Em volta disso: Atividades (tarefas, reuniões, ligações), Produtos e listas de preço, Relatórios, Metas, Aprovações e uma área de Administração grande.

## 2. Sistema visual atual- QUE NÃO PRECISA SER SEGUIDO, FIQUE AVONTADE PARA GERAR ALGO NOVO.
**Cores (tema escuro, padrão)**
- Fundos: `#000000` (página), `#080808` (secundário, sidebar, inputs), `#111111` (superfície), `#1a1a1a` (hover/elevado)
- Borda: `#262626`
- Texto: `#fafafa` (principal), `#a3a3a3` (secundário), `#525252` (apagado)
- Acento: ciano `#06b6d4` (hover `#22d3ee`). Texto sobre o acento é preto.
- Perigo `#ef4444`, sucesso `#22c55e`, aviso `#f59e0b`, info `#60a5fa`

**Cores (tema claro)**: fundo `#ffffff`, secundário `#f5f5f5`, borda `#e5e5e5`, texto `#171717`, acento `#0891b2`.

**Tipografia**: fonte do sistema (Segoe UI/Roboto/etc.), sem webfont. Corpo 13–14px. Títulos de página 20–22px, peso 600. Rótulos de formulário e cabeçalho de tabela em CAIXA ALTA, 10–12px, cor apagada.

**Formas**: raio 8px (inputs, botões), 10px (cards), 12px (modais, colunas do kanban), pílula 999px (badges). Espaçamentos de 6/8/12/14/18/24px.

**Padrões de componente**
- Botão primário: fundo ciano, 34–36px de altura, peso 600. Secundário: fundo `#111` com borda. Perigo: contorno vermelho. Ganhar: contorno verde.
- Badge: pílula 11px com fundo translúcido (neutro, sucesso, perigo, aviso, info, destaque).
- Tabela: cabeçalho sticky, linhas de ~40px, hover cinza, ordenação por clique no cabeçalho.
- Modal centralizado (440–560px) para criação rápida. Slide-over pela direita (460–640px) para edição maior. Toasts para feedback.
- Abas com sublinhado de 2px ciano na ativa e contador em pílula.

## 3. Layout global (todas as telas logadas)
- **Sidebar esquerda** de 220px (recolhe para 64px só com ícones). Topo com logo. Itens: Resumo, Clientes, Contatos, Negócios, Atividades, Propostas, Pedidos, Produtos, Relatórios, Metas, Aprovações, Administração (só admin). Item ativo com fundo ciano e texto preto. Botão circular de recolher na base.
- **Header** de 56px: botão de menu, **busca global** (atalho `/`, resultados agrupados por tipo), botão **"+ Criar"** (dropdown: novo cliente, negócio, atividade, proposta, contato), ícone de atalhos de teclado, alternância claro/escuro e menu do usuário (avatar com iniciais, nome, Meu Perfil, Configurações, Sair).
- **Área de conteúdo** com padding de 24px.

## 4. Telas

### Login
Tela dividida em dois painéis. Esquerdo (55%): fundo preto com grid ciano sutil e brilho animado, emblema girando, logo, título "Consulte **negócios**, gerencie regras e otimize suas vendas.", parágrafo e 3 itens com check (funil em tempo real, automações e integrações, propostas e aprovações). Direito: badge "Acessando: AST Comercial", "Bem-vindo(a)", campos E-mail e Senha (com botão de mostrar/ocultar), botão "Entrar", mensagem de erro inline, rodapé. No mobile, só o formulário.

### Resumo (home)
Título "Resumo" e seletor de período. Linha de 5 cartões de indicador (ícone, título em caixa alta, número de 26px): Negócios em aberto, Ganhos do período, Conversão (%), Atividades (hoje/atrasadas), Propostas aguardando. Valores em dinheiro aparecem um por moeda. Abaixo, grade de 2 colunas: **Funil resumido** (seletor de funil, totais por etapa) e **Minhas atividades** (alternar minhas/todas, concluir na lista). Largura total: **Negócios recentes**. Estado vazio com foguete e botão "Criar primeiro negócio".

### Clientes (lista)
Padrão de lista (ver seção 5). Colunas: Nome (avatar com inicial), Documento, E-mail, Telefone, Cidade, UF, Status (bolinha colorida), Origem, Situação (ativo/inativo), Criado em. Botão "Novo" abre modal com formulário dinâmico (campos e seções configuráveis no admin).

### Cliente (detalhe)
Link "← Clientes". Cabeçalho: avatar de iniciais, nome, badge de status, badge "Inativo", linha de meta com ícones (documento, e-mail, telefone, cidade/UF) e chips de contatos principais. Abas: **Dados** (seções colapsáveis em grade, botão Editar → Salvar/Cancelar), **Contatos**, **Negócios**, **Propostas**, **Atividades**, **Histórico** (timeline vertical com ponto-ícone, título, data, autor, frases de alteração).

### Contatos (lista)
Colunas: Nome (avatar), Cliente, Cargo, E-mail, Telefone, Decisor (sim/não), Criado em. Modal de 560px para criar e editar: Cliente (busca com lista), Nome*, E-mail, Telefone, Cargo, CPF, marcação de decisor.

### Negócios (kanban e tabela)
Alternância segmentada **Funil | Tabela** no topo.
- Barra do funil: seletor de funil, busca, responsável (Todos/Meus/usuário), situação (abertos/ganhos/perdidos), botão "+ Novo negócio".
- **Kanban**: colunas de 300px (fundo `#080808`, raio 12px) com nome da etapa em caixa alta, contador, botão "+" e total em ciano por moeda. **Cards** (arrastáveis): título, cliente com ícone, barra de progresso do checklist (com cadeado se bloqueia), valor em ciano e negrito, tag de ganho/perdido, data de fechamento, avatar do responsável e menu "⋮" (Mover para…, Ganhar, Perder). Arrastar destaca a coluna destino. Carregamento incremental e esqueletos.
- **Tabela**: Título, Valor, Previsão, Situação, Criado em.
- Modais: Novo negócio (título, cliente, valor, moeda, etapa) e Perder negócio (motivo).

### Negócio (detalhe)
Coluna central de até 1100px. Cartão de cabeçalho: título, badge de status, botões **Ganhar** (verde) e **Perder** (vermelho) ou **Reabrir**. Grade com Cliente, Valor, Responsável (edição inline), Funil, Previsão, Motivo da perda. **Stepper de etapas** numerado (feitas com check, atual destacada). Abas: Dados, Contatos, Atividades, Propostas, **Produtos** (busca de produto, item avulso, tabela editável: produto, qtd, preço, desconto %, total), **Checklist** (progresso, obrigatórios pendentes bloqueiam avanço), Histórico.

### Atividades
Cabeçalho com alternância **Lista | Calendário** e "+ Nova atividade". Filtros: busca, responsável, tipo, vínculo.
- **Lista**: seções colapsáveis **Atrasadas** (vermelho), **Hoje** (ciano), **Próximas** (azul), **Concluídas** (verde, recolhida). Cada item: check circular, ícone colorido do tipo, título, data/hora, avatar do responsável, chip do vínculo (cliente/contato/negócio).
- **Calendário**: mês e semana, navegação ‹ Hoje ›. Clique no dia cria, clique na atividade edita.
- **Slide-over de 480px**: título, tipo (chips com ícone), data, hora, vínculo (busca), descrição, Excluir/Cancelar/Salvar.

### Propostas (lista)
Colunas: Nº, Título, Valor, **Status** (Pendente, Aprovada, Rejeitada, Em revisão, em badges), **Resposta do cliente** (Aguardando, Aceita, Recusada), Situação, Criado em. Modal "Nova proposta".

### Proposta (detalhe)
Cabeçalho: número, título, cliente, badges de status e "Compartilhada", valor total em destaque. Botões **Aprovar**, **Rejeitar**, **Compartilhar**, **Gerar pedido**. Blocos: trilha de aprovação por níveis, "Resposta do cliente" (status, data, quem, e-mail, motivo da recusa), barra com o link público e botão Copiar. Abas: **Itens** (tabela + rodapé fixo de Subtotal, Desconto, Frete, Total), **Parcelas**, **Condições** (desconto, frete, forma de pagamento, nº de parcelas, prazo de entrega, validade, observações), **Documento** (modelo gerado).

### Proposta pública (cliente final, sem login nem menu)
Página simples: empresa, "Proposta nº …", título, "Para: cliente", selo de status. Cartão com valor total e validade. Tabelas de Itens e Parcelas. Documento embutido (iframe). Bloco "Sua resposta": **Aceitar** (pede nome e e-mail) ou **Recusar** (motivo opcional). Estados: carregando, não encontrada, já respondida, sucesso. Deve funcionar bem no celular.

### Pedidos (lista) e Pedido (detalhe)
Lista: Nº, Título, Cliente, Etapa, Valor, Data. Detalhe: cabeçalho com número, cliente, badge de etapa e valor total. Blocos: **Etapa** (botões em pílula, atual destacada), **Condições** (pagamento, parcelas, desconto, frete, links para proposta e negócio), **Itens** (tabela), **Observações**.

### Produtos
Abas **Produtos | Listas de preço**. Produtos: tabela com Código, Nome (avatar), Família, Grupo, Preço, Disponível, Status. Listas de preço: duas colunas (lista de listas com vigência e badges "Padrão"/moeda, e à direita o formulário e a edição de preços por produto). Modal "Novo produto" (nome, código, moeda, preço base).
**Detalhe do produto**: avatar, nome, badges Disponível/Indisponível, meta (código, unidade, família, grupo), preço base à direita. Abas: Dados, Preços, Negócios, Propostas, Histórico.

### Relatórios
Duas colunas. **Lateral "Painéis"**: botão "+ Novo" e lista (ícone de cadeado = privado, grupo = compartilhado, quantidade de gráficos, ações renomear/compartilhar/excluir). **Principal**: nome e descrição do painel, seletor de período, atualizar, **Apresentar** (tela cheia), **Novo gráfico**. Grade de cartões de gráfico com largura de 1 a 4 colunas, setas para mover, editar, excluir e ampliar. **Editor de gráfico** em slide-over de 640px com pré-visualização ao vivo: título, tipo (segmentado com ícones), largura, entidade, cálculo, campo de valor, agrupar por.

### Metas
Título, período, "+ Nova meta". Filtros segmentados de período e escopo. Grade de cards: nome, badge da métrica, responsável, percentual grande, "realizado de alvo", barra de progresso (verde acima de 100%), projeção ("No ritmo"/"Abaixo do ritmo"), "dia X de Y", link "Evolução e ranking" (gráfico e top 5 por usuário). Slide-over de 460px: nome, métrica, alvo, moeda, responsável (usuário, equipe ou empresa), funil, início e fim.

### Aprovações
Título e botão Atualizar. Abas: **Pendentes para mim** (com contador), **Solicitadas por mim**, **Histórico**. Cards: número, título (link), cliente, badges de situação e "Nível X/Y", e dados de Valor, Desconto, Fluxo, Solicitado por. Botões Aprovar e Rejeitar abrem modal (motivo obrigatório ao rejeitar). Estado vazio com ícone de check.

### Editor de modelo de documento (tela cheia, só admin)
Header com voltar, nome do modelo, status e **Salvar**. Barra de ferramentas (negrito, itálico, sublinhado, tachado, alinhamento, listas, linha, tabela, "Código fonte"). Abas de seções com "+ Nova seção". Sidebar esquerda com abas **Campos** (campos mescláveis agrupados por entidade em acordeão, clique insere) e **Blocos**. Área central de edição WYSIWYG ou HTML.

### Administração
Página com grade de categorias; cada categoria tem título em caixa alta e cards-botão com ícone ciano e rótulo (hover: sobe 2px, borda ciano). Clicar abre o painel por cima da página, com botão "←" e título.

| Categoria | Painéis |
|---|---|
| Geral | Dados da empresa, Campos e formulários, Funis, Automações, Fila de automações, Etiquetas, Moedas |
| Usuários | Tabela de usuários, Equipes e colaboradores, Cargos, Departamentos, Perfis e permissões, Registro de atividades |
| Clientes e produtos | Origens de contato, Ramos de atividade, Portes de empresa, Status de cliente, Famílias de produto, Grupos de produto |
| Propostas e vendas | Modelos de documentos, Status de negócio, Motivos de perda, Fluxos de aprovação |
| Integrações | Integrações e aplicativos, Usuários de integração, Importar da Ploomes, Importação de dados |

Padrões dos painéis:
- **Cadastros simples** (origens, ramos, portes, cargos, etiquetas, moedas etc.): barra com busca, "Novo …" e total, tabela com lápis e lixeira, modal de 520px gerado por configuração.
- **Dados da empresa**: formulário em 2 colunas (nome, razão social, CNPJ, e-mail, telefone, CEP, endereço, cidade, estado, logo com preview).
- **Campos e formulários**: aba Campos (cards por entidade com contagem, tabela de campos personalizados, editor de fórmula) e aba Formulários (sidebar de formulários por entidade e editor de seções e colunas).
- **Funis**: lista lateral e editor com "Dados do funil" (nome, regras de retorno e passagem por etapas, Salvar/Arquivar) e "Etapas" numeradas editáveis (dias para expirar, checklist por etapa).
- **Automações**: lista de entidades, lista de automações com busca, editor de regras e histórico de execuções. **Fila**: filtro por status, pausar/retomar atualização.
- **Usuários**: tabela com avatar, perfil, cargo, departamento, último acesso, status. **Perfis e permissões**: abas por perfil e matriz Entidade × ações.
- **Fluxos de aprovação**: aviso explicativo e tabela de fluxos com editor de níveis.
- **Usuários de integração**: token mostrado uma vez em bloco monoespaçado.
- **Importar da Ploomes**: assistente em 3 passos (API Key, entidade em cards, seleção de campos). **Importação de dados**: assistente em passos (entidade, arquivo CSV, mapeamento) e histórico.

## 5. Padrões reutilizáveis
- **Tela de lista** (Clientes, Contatos, Pedidos, Propostas, Produtos, Negócios em tabela): barra superior com busca (280px) e, à direita, Filtros, Colunas, Exportar CSV, contador "N registros" e "+ Novo". Abaixo, sidebar de 200px com abas de filtros salvos ("Todos" e as criadas pelo usuário) e a tabela. Rodapé com "Mostrando X–Y de Z" e paginação.
- **Tela de detalhe**: link de voltar, cartão de cabeçalho (identidade, badges, ações principais), abas, conteúdo em seções colapsáveis em grade.
- **Estados**: carregando (esqueleto ou spinner), vazio (ícone grande, texto e botão), erro (mensagem e "Tentar novamente").
- **Permissões**: itens de menu e botões somem conforme o perfil.

## 6. Pontos fracos de UX que vale pedir ao Gemini para resolver
Observações minhas a partir do código, não validadas com usuários:
- Visual quase todo preto e cinza, com um único acento ciano. Pouca hierarquia entre cartões e fundo, pois os fundos são `#000`, `#080808`, `#111` e `#1a1a1a`.
- Texto preto sobre ciano nos botões da lista, mas texto branco sobre ciano nos botões do admin. Os dois estilos coexistem.
- Fonte do sistema, sem identidade tipográfica.
- Cada tela monta seu próprio cabeçalho (h1 em tamanhos variados, h2 em Atividades e Metas). Não há cabeçalho de página padronizado.
- Administração: uma grade de 25 cards de mesmo peso visual, e o painel abre sobreposto à página.
- Menu do usuário tem "Meu Perfil" e "Configurações" sem ação.
