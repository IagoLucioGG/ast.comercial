# Aceite do cliente 01: Comercial do dia a dia

Área: negócios, funis, clientes e contatos, atividades, Resumo (briefing e radar), metas e relatórios.
Prefixo dos cenários: `COM`. Branch de trabalho: `wt/funil`.

## 1. Visão geral

Esta área é o que o gestor comercial e os vendedores usam todos os dias. O vendedor cadastra cliente e negócio,
acompanha o negócio no quadro (Kanban) ou na tabela, agenda atividades e fecha (ganha ou perde) o negócio. O gestor
confere o Resumo da manhã, as metas e os relatórios. O administrador configura os funis: quem os vê, as regras para
ganhar e perder, os motivos de perda, os formulários e a aparência. Tudo o que o funil proíbe é recusado também pelo
servidor (API e automações), não só escondido na tela.

Os menus são: **Resumo**, **Negócios**, **Clientes**, **Contatos**, **Atividades**, **Metas**, **Relatórios** e
**Configurações** (só administrador). Os cadastros do funil ficam em Configurações.

## 2. O que foi entregue

Legenda de permissão: **Vendedor** = perfil Vendedor padrão (negócios e atividades só os próprios; clientes,
contatos e propostas de todos, sem excluir). **Gestor** = perfil Gestor comercial (tudo do grupo Comercial, todos os
registros, pode reabrir e mesclar). **Admin** = Administrador. O item entre parênteses é a linha da tabela
`docs/paridade-configuracao-ploomes.md`.

### 2.1 Negócios

- **Quadro (Kanban) e tabela.** Menu Negócios, título "Fluxo de negócios" (o nome muda conforme a nomenclatura do
  funil). O seletor **Funil** escolhe o funil. Na visão Tabela existe também **Todos os funis**. A preferência de
  modo, funil e recorte fica guardada por usuário no navegador. A busca procura no título e no cliente.
  O seletor **Situação** tem Abertos, Ganhos, Perdidos e Todos. O recorte tem **Meus**, **Minha equipe** e
  **Todos**; fora de "Meus" aparece o seletor **Responsável** com a quantidade de negócios abertos de cada pessoa.
  O quadro mostra uma coluna por etapa e, na situação Abertos, uma coluna final de ganhos do mês. Cada coluna mostra
  a soma dos cartões carregados, por moeda.
- **Card do negócio.** Mostra título, cliente, responsável, saúde (%), valor, dias na etapa, próxima atividade e
  etiquetas. Quando o prazo da etapa passa, aparece "Prazo da etapa vencido". O menu ⋮ do card tem **Mover para…**
  (as outras etapas), o botão de ganhar, o de perder e, em negócio fechado, **Reabrir**. Em tela de toque não há
  arrastar: o caminho é o menu ⋮. Com o mouse, arrasta-se o card para outra etapa.
- **Painel lateral.** Clicar no título do card abre o painel: próximo passo, etiquetas (botão **Editar**, escolher e
  **Salvar**), linha do tempo, **Abrir completo**, e os botões de ganhar e perder.
- **Novo negócio** (botão **Criar** do topo, **Novo** na tabela ou o "+" da coluna). Campos: Título (obrigatório),
  Cliente (obrigatório, com busca), Contato principal, Valor e Moeda, **Responsável** (o usuário que cria, por
  padrão), **Previsão de fechamento**, os campos do formulário rápido do funil e **Etapa**. O servidor recusa
  responsável inexistente ("O responsável informado não existe.") e etapa de outro funil.
- **Detalhe do negócio** (`/negocios/{id}`). Cabeçalho com status (lista de status de andamento do funil quando há
  mais de um), valor, cliente, **Responsável** (lápis para trocar), funil (ícone para mover para outro funil),
  previsão e motivo da perda. Faixa de "próximo passo": **Próxima atividade** (ou aviso de que não há), "N dias na
  etapa", "Prazo da etapa vencido" e "N dias sem movimentação". Barra de etapas clicável. Colaboradores do registro.
  Abas: Dados, Contatos, Atividades, Propostas, Produtos, Checklist e Histórico. As abas de módulos desligados somem.
- **Ganhar.** Modal "Ganhar negócio" com **Marcar como ganho**. Antes, o modal verifica as exigências e lista o que
  falta: contato principal, produtos, dados completos do cliente (CNPJ/CPF válido, endereço, cidade, estado e CEP),
  última etapa, itens obrigatórios do checklist e aprovação (com o botão **Solicitar aprovação**). O servidor repete
  a conferência e responde 422 com "Não é possível ganhar este negócio." mais as pendências.
- **Perder.** Modal "Perder negócio": **Motivo da perda** (só os motivos do funil e os sem funil). Funil que exige
  motivo recusa sem ele: "Este funil exige informar o motivo da perda." (item 1.9).
- **Fechamento só pelas ações próprias.** Ganhar, perder e reabrir não se fazem editando o status ou a data de
  fechamento: o servidor responde "Para ganhar, perder ou reabrir um negócio, use as ações Ganhar, Perder e Reabrir."
  Negócio já ganho, perdido ou aberto recebe a mensagem do estado ("Este negócio já está ganho.", "Este negócio está
  perdido. Reabra o negócio antes de ganhá-lo."). Negócio fechado não muda de etapa nem de funil.
- **Permissões de fechamento** (item 3.7). Ganhar e perder: quem edita o negócio, salvo perfil com "pode ganhar/perder"
  desligado (403). Reabrir: por padrão só Gestor e Admin. Remanejar: quem edita. O Vendedor só age nos próprios
  negócios, nos de que é colaborador, e vê só o que o escopo permite.
- **Reabrir.** Volta o status para o padrão do funil e limpa o motivo da perda e a data de fechamento.
- **Remanejar** (item 1.8). Ícone de setas ao lado do funil no cabeçalho: "Mover para outro funil" com **Funil de
  destino**, **Etapa** e **Mover negócio**. O funil de origem pode permitir qualquer funil, só uma lista ou nenhum.
  O servidor também confere o acesso ao funil de destino e a permissão do perfil. O status volta ao padrão do novo
  funil só se o status atual não existir nele.
- **Etiquetas** (item 7.4). Escolhidas no painel lateral; só etiquetas válidas para negócio. Exige poder editar o
  negócio (403) e ver o negócio (404).
- **Indicadores de saúde.** Saúde de 0 a 100, começa em 100: parado além do prazo da etapa −25 (além do dobro −40;
  prazo padrão 15 dias), cada atividade atrasada −15 (máximo −30), sem próxima atividade −10, previsão vencida −15,
  proposta recusada −20 ou vencida −10. Bom a partir de 70, Atenção de 45 a 69, **Risco** abaixo de 45.
- **Destaque de "não lidos"** (item 1.16). Nos funis com a opção ligada, o responsável e os colaboradores veem um
  ponto no card e na tabela quando outra pessoa, uma automação ou uma integração mexe no negócio. Abrir o negócio
  tira o ponto. O botão **Com novidades** (com a contagem) filtra só esses negócios. Quem fez a alteração não é marcado.
- **Campos do card** (item 10.3). Até 6 campos por funil, em ordem: do sistema (Cliente, Responsável, Saúde, Valor,
  Dias na etapa, Etiquetas, Previsão de fechamento, Próxima atividade, Criado em) ou personalizados do negócio. O
  padrão são os seis primeiros do sistema; o título aparece sempre.
- **Checklist da etapa** (item 1.19). Itens obrigatórios travam a saída da etapa e o ganho ("Conclua os itens
  obrigatórios da etapa X: ..."). Item ligado a campo conclui sozinho quando o campo é preenchido e não se marca à
  mão. Voltar a uma etapa anterior não é travado.

### 2.2 Funis (Configurações > Geral > Funis; só Admin)

Lista de funis à esquerda (campo "Novo funil" e botão "Criar funil") e, à direita, o editor com **Salvar** e
**Arquivar funil**. Funil ou etapa com negócios abertos não se arquiva. Blocos do editor:

- **Dados do funil**: nome e descrição (item 1.1).
- **Aparência e textos** (itens 1.21 a 1.23): nome da unidade no singular e no plural (as duas juntas ou nenhuma),
  gênero, ícone, cor, texto e cor dos botões **Ganhar** e **Perder** (30 caracteres, cor `#RRGGBB`). Os textos valem
  em Negócios, detalhe, modais e no botão do topo. O menu lateral continua "Negócios". Os status Ganho e Perdido do
  sistema não mudam.
- **Regras de movimentação** (itens 1.3 e 1.4): **Proibir retorno de etapa** e **Exigir passar por todas as etapas**.
- **Para ganhar** (itens 1.6, 1.7): **Permitir ganhar negócios neste funil**, **Exigir contato principal**, **Exigir
  produtos no negócio**, **Exigir dados completos do cliente**, **Ganhar só na última etapa**.
- **Para perder**: **Permitir perder negócios neste funil** e **Exigir motivo da perda**.
- **Propostas e visualizações** (itens 1.12, 1.14, 1.15): **Permitir gerar propostas**, **Pode mesclar negócios deste
  funil** e as visualizações **Kanban** e **Tabela** (ao menos uma).
- **Quem pode ver este funil** (item 1.5): usuários, equipes e perfis. Lista vazia = todos veem. Admin vê sempre.
  Responsável e colaborador de um negócio continuam vendo o negócio.
- **Remanejamento** (item 1.8): **Para qualquer funil**, **Só para alguns funis** ou **Não permitir remanejar**.
- **Formulários deste funil** (item 1.11): **Formulário do negócio** (aba Dados) e **Formulário rápido (novo
  negócio)**.
- **Kanban, produtos e propostas**: **Destacar negócios com atualização não lida** (1.16), **Executar automações com
  o usuário de automação** (1.18), **Abrir a janela do produto ao adicionar** (1.24), **Abrir propostas em tela
  cheia** (1.24) e **Campos do card do kanban** (10.3, botão **Personalizar card**).
- **Status dos negócios** (item 1.10): **Usar status próprios neste funil**, ordem, padrão e **Salvar status**. O
  servidor recusa status fora do funil.
- **Etapas** (itens 1.2, 1.25): nome, **Expira em N dias** (vazio ou 0 = sem prazo), **Configurar automações** (abre
  Automações já filtrado pela etapa), checklists da etapa, subir, descer e remover. O gatilho de automação
  **Vencido** dispara uma vez por entrada do negócio na etapa, só para negócio aberto com prazo.
- **Motivos de perda** ficam em Configurações > Opções pré-cadastradas > Motivos de perda, com **Vale para os
  funis** (item 1.9). Sem funil marcado, o motivo vale para todos. **Tipos de atividade**, **Tipos de interação**,
  **Etiquetas** e **Status de negócio** ficam no mesmo grupo (itens 7.1 a 7.4).

### 2.3 Clientes e contatos

- **Cadastro** (menu Clientes, botão **Novo**, janela "Novo Cliente", botão **Criar**). O vendedor que cria fica como
  responsável. O Vendedor não exclui cliente (403).
- **Consulta de CNPJ.** Ao sair do campo Documento com um CNPJ válido (só no cadastro novo), o sistema consulta a
  BrasilAPI e preenche só os campos vazios, avisando "Dados preenchidos pela Receita (situação: ...). Confira antes
  de criar." Se a consulta falha: "Não foi possível consultar o CNPJ. Preencha os dados manualmente." O servidor
  responde 400 para CNPJ inválido (sem chamar o serviço externo), 404 para CNPJ que não existe e 502 com o serviço fora.
- **Nome repetido.** O servidor devolve conflito ("Já existe um cliente chamado "X" (nº N).") e a tela pede
  confirmação; confirmando, o repetido é gravado. **CNPJ repetido** é bloqueado, mesmo escrito com outra formatação.
- **Detalhe do cliente** (`/clientes/{id}`). Cabeçalho com **Novo negócio** (já com o cliente escolhido) e **Nova
  atividade**, telefone e e-mail clicáveis e o **Resumo do cliente**: responsável, negócios abertos (com o valor em
  aberto), última atividade ("há N dias") e próxima atividade, e contatos principais. Abas: Dados, Contatos, Negócios,
  Propostas, Atividades e Histórico. **Colaboradores** (botão **Editar**, busca de usuário): só usuários ativos da
  empresa. Botões **Mesclar com…** e de LGPD (anonimizar e exportar de pessoa física, item 2.22, coberto no documento
  de campos) aparecem conforme a permissão.
- **Contatos** (menu Contatos e aba Contatos do cliente). O contato pertence a um cliente. O contato principal do
  negócio precisa ser do cliente do negócio (422 "O contato informado não existe ou não pertence ao cliente do
  negócio.").
- **Registrar interação** (aba Histórico do cliente, contato ou negócio; itens 7.3). Botão **Registrar interação**:
  Tipo (cadastrado em Tipos de interação), Data e hora (não pode estar no futuro) e Texto (obrigatório). Aparece na
  linha do tempo com o tipo; só o autor ou o Admin edita e exclui. O filtro **Tipo de registro** separa os eventos.
- **Duplicados e mesclagem** (Configurações > Gestão de dados > Duplicados; item 11.5). Varredura de clientes
  (mesmo CNPJ/CPF, nome, e-mail ou telefone) e de contatos (mesmo e-mail ou nome no cliente), em grupos, com o botão
  **Mesclar** em cada registro. A janela "Mesclar" mostra os campos lado a lado, deixa trocar quem fica (**Trocar
  qual fica**) e escolher campo a campo. Os vínculos (negócios, contatos, propostas, atividades) vão para o registro
  que fica, sem duplicar; o que sai é inativado e o histórico registra a mesclagem. Também existe **Mesclar com…** no
  cliente, no contato e no negócio. Exige a permissão "Mesclar" nos dois registros (padrão: quem pode excluir).
  Negócios só se mesclam dentro do mesmo funil e se o funil permite.

### 2.4 Atividades

- **Criar** (menu Atividades > **Nova atividade**, ou pelo cliente, contato e negócio). Título (obrigatório), Tipo
  (padrão da empresa), Vencimento e Hora (**padrão: a próxima hora cheia; depois das 23h, amanhã às 09:00**),
  Responsável (padrão: quem cria), Vínculo e Descrição. **O formulário aceita um único vínculo** (negócio, cliente
  ou contato), escolhido por busca. Pela aba Atividades do negócio, a atividade fica ligada ao negócio e ao cliente
  dele. O servidor recusa responsável ou tipo inexistentes.
- **Lista.** Seções **Hoje**, **Atrasadas** (as 5 primeiras; **Ver todas as N atrasadas** abre o resto),
  **Próximas** e **Concluídas**, cada uma com a contagem. Filtros por responsável (Todos, Meus), tipo e vínculo e a
  busca por atividade ou vínculo. Cada linha tem caixa de seleção, botão de concluir e menu **Reagendar** (atalhos como Amanhã e Próxima semana, e **Escolher
  data…**). Selecionando várias, o menu **Ações nas selecionadas** tem **Concluir** e o reagendar em lote.
- **Calendário.** Alterna **Lista** e **Calendário**; no calendário, **Mês**, **Semana** e **Dia**, com **Período
  anterior**, **Hoje** e **Próximo período**. Arrastar a atividade para outro dia muda o vencimento. **Nova atividade
  neste dia** abre o formulário com o dia.
- **Tipos de atividade** (Configurações > Opções pré-cadastradas; item 7.2). Nome, ícone `mdi-…`, cor, ordem e
  padrão. Uma empresa nova começa com cinco tipos (Tarefa é o padrão). Tipo padrão ou em uso não se exclui.
- **Adicionar à agenda.** Na atividade com data, baixa um arquivo `.ics` que abre no Outlook, Google Agenda ou
  qualquer calendário (item 11.4). Em **Minha conta** há o link para assinar a agenda inteira.
- **Quem vê.** O Vendedor vê e conclui só as próprias atividades.

### 2.5 Resumo: briefing e radar do dia

Menu **Resumo**. Cabeçalho com a saudação e o recorte **Meus**, **Minha equipe** e **Todos**. O briefing é montado só
com regras sobre os dados, sem depender do modelo de IA, e aparece com o módulo Ast ligado (Configurações > Geral >
Módulos do sistema). Mostra: frases do dia; quatro números (**Negócios abertos** e o valor, **Atividades hoje** e as
atrasadas, **Propostas vencendo** nos próximos 7 dias, **Em risco** com saúde abaixo de 45%) e o **Radar do dia**,
com até 12 itens: atividades atrasadas (as 5 mais antigas, nível risco), negócios em risco (5, nível risco), atividades
de hoje (5, nível atenção) e propostas vencendo (5, nível atenção). Clicar no item abre o negócio, a atividade ou a
proposta. Nas atividades há **Concluir** e **Reagendar** sem sair do Resumo. O respeito à visibilidade é o do usuário:
quem não vê a atividade de outro não a vê no radar, em nenhum recorte. Os botões de sugestão fazem perguntas ao Ast
e dependem de o Ast estar configurado (Configurações > Ast (IA)).

### 2.6 Metas (menu Metas; item 9.5)

- Filtros: período **Mês atual**, **Trimestre**, **Ano** ou **Personalizado**; escopo **Minhas**, **Equipe** e
  **Empresa**. Sem meta própria, a tela mostra as metas da equipe ou da empresa e avisa.
- **Nova meta** (painel lateral; só quem tem permissão de criar, normalmente o Admin e o Gestor): Nome, **Métrica**,
  Alvo, Moeda (só nas métricas de valor), **Responsável** (Usuário, Equipe ou Empresa inteira), Funil (opcional),
  Início, Fim e Cor.
- **Cinco métricas fixas** e como cada uma conta, dentro do período e do funil da meta:
  **Valor ganho** (soma dos negócios ganhos pela data de fechamento, na moeda da meta; negócio sem moeda conta na
  moeda padrão; moeda obrigatória), **Negócios ganhos** (quantidade), **Negócios criados** (pela data de criação),
  **Atividades concluídas** (pela data de conclusão; com funil, só as de negócios do funil) e **Propostas
  aprovadas** (última revisão aprovada; modelos não contam; vale a data da última aprovação).
- **Meta personalizada** (sexta opção da métrica): conta negócios, atividades, propostas ou clientes, com Contagem,
  Soma ou Média, **Campo de data do período**, **Filtros** (campos do sistema, personalizados e etiqueta) e o quadro
  **Realizado atual** (prévia sem salvar). O período usa o fuso da conta.
- **Cartão da meta**: percentual, "X de Y", barra, projeção ("No ritmo" ou "Abaixo do ritmo"), "dia N de M" e
  **Evolução e ranking** (gráfico e top 5 por responsável; metas de usuário não têm ranking). Cor da meta pinta a barra.
- **Validações do servidor**: nome obrigatório, alvo maior que zero, fim depois do início, usuário e equipe não juntos,
  usuário, equipe, funil e moeda existentes, cor `#RRGGBB` (gravada em minúsculas), escopo `usuario`, `equipe` ou
  `empresa`. Métrica de contagem descarta a moeda.
- Vendedor vê o progresso das metas, mas não cria, edita nem exclui (403).

### 2.7 Relatórios (menu Relatórios)

- **Painéis** (botão **Novo**) com gráficos (**Novo gráfico** ou **Adicionar gráfico**). Cada gráfico escolhe a
  entidade (negócios, atividades, propostas, clientes e itens de negócio), a agregação, o agrupamento, filtros,
  período, tipo (barras e outros) e a largura de 1 a 4 colunas. **Período do painel** e **Período de cada gráfico**,
  **Atualizar dados** e **Apresentar** (modo apresentação).
- **Privado por padrão.** O painel novo é visível só para quem o criou e para o Admin. **Compartilhar** (ou o campo
  "Compartilhar com todos da empresa" ao criar) deixa todos consultarem; quem não é o criador nem Admin não altera, não
  exclui e não cria gráfico ("Somente o criador do painel ou um administrador pode alterá-lo.").
- **Regras do servidor**: nome do painel obrigatório e de até 200 caracteres; título do gráfico obrigatório; largura
  de 1 a 4; tipo e agregação válidos; a definição inteira é conferida contra a lista de campos permitidos.
- **Os dados respeitam o que cada usuário vê.** O mesmo gráfico dá totais diferentes para o Admin e para um Vendedor
  que só vê os próprios negócios. Excluir painel ou gráfico é lógico (os registros ficam inativos).

## 3. Configuração necessária em produção

| Item | Para quê |
|---|---|
| Saída HTTPS para `brasilapi.com.br` | Consulta de CNPJ no cadastro de cliente. O host é fixo no código e não há chave. Sem acesso, a tela avisa e o cadastro segue manual. |
| `App:UrlPublica` | Links da agenda por assinatura (`.ics`) e dos e-mails de automação. Sem ela os links saem com o endereço errado. |
| `Email:Smtp` | E-mail das automações ligadas ao gatilho **Vencido** e aos negócios (ação "Enviar e-mail"). |
| Fuso horário da conta (Configurações) | Define o que é "hoje" no briefing e no radar e o período das metas personalizadas. |
| Módulos (Configurações > Módulos do sistema) | Metas, Relatórios, Atividades e Ast precisam estar ligados para a empresa e para o perfil. |
| Ast (IA): provedor, modelo e chave | Só para as perguntas ao Ast. O briefing e o radar não dependem disso. |
| Perfis (Configurações > Perfis de usuário) | Conferir "pode ganhar/perder", "pode reabrir", "pode remanejar" e "mesclar" de cada perfil. |

## 4. Roteiro de aceite do cliente

Regras para quem conduz: use os logins de demonstração (admin `admin@astcomercial.com` / `admin123`; vendedores
`carlos@`, `wania@`, `rafael@`, `juliana@astcomercial.com` / `Demo@2026!`). "Cobertura automatizada" aponta o teste que
já prova o cenário; "manual" quer dizer que só a pessoa, olhando a tela, confere. Siglas: **INT** = integração
(`tests/AST.Comercial.Tests/Integracao`), **VIT** = vitest (`AST.Comercial.Web/src/**/__tests__`), **E2E** =
Playwright (`AST.Comercial.Web/e2e`). Os testes marcados com (novo) foram escritos nesta rodada.

### Negócios

#### COM-NEG-01 Criar negócio com responsável e previsão
- **Objetivo:** cadastrar um negócio novo e ver o card no quadro.
- **Pré-condições:** logado como Carlos; existe ao menos um cliente.
- **Passos:** 1. Menu **Negócios**. 2. Botão **Criar**. 3. Em **Título \*** digite "Implantação Teste". 4. Em **Cliente
  \*** digite as primeiras letras e escolha o cliente na lista. 5. Informe **Valor** `12.500,00`. 6. Confira que
  **Responsável** é o Carlos e escolha uma **Previsão de fechamento**. 7. Confira a **Etapa** e clique **Criar**.
  8. Repita, mas clique **Criar** sem preencher nada.
- **Resultado esperado:** o card aparece na etapa escolhida com o valor, e o toast diz "Negócio criado.". O responsável
  é o Carlos. Sem preencher, a janela fica aberta com "Informe o título." e "Selecione um cliente da lista.".
  Um administrador que escolhe outro responsável cria o negócio na carteira dele.
- **Cobertura automatizada:** E2E `negocios.e2e.ts` "cria pelo formulário e o card aparece no funil" e "formulário
  recusa salvar sem título e sem cliente"; INT `AceiteNegociosTests.Novo_negocio_vai_para_quem_criou_ou_para_o_responsavel_escolhido_com_a_previsao`
  (novo) inclui responsável inexistente (422). O quadro de campos do formulário rápido está no COM-FUN-04.

#### COM-NEG-02 Quadro e tabela: filtros e visões
- **Objetivo:** localizar negócios por funil, recorte, responsável, situação e busca, e alternar Kanban e Tabela.
- **Pré-condições:** logado como admin; dois funis; negócios de vendedores diferentes.
- **Passos:** 1. Em **Negócios**, troque o seletor **Funil**. 2. Clique em **Meus**, **Minha equipe** e **Todos**.
  3. Em **Todos**, escolha uma pessoa em **Responsável**. 4. Troque **Situação** para Ganhos, Perdidos e Todos.
  5. Digite parte do título ou do cliente em **Pesquisar negócios**. 6. Clique no ícone **Tabela** do grupo "Modo de
  visualização" e, no seletor **Funil**, escolha **Todos os funis**. 7. Volte para o ícone **Funil**.
- **Resultado esperado:** cada filtro muda os cards e a frase abaixo ("Mostrando os negócios da sua equipe." etc.).
  Os números ao lado de cada responsável são os negócios abertos dele. **Todos os funis** só existe na Tabela. Com o
  funil sem Kanban (ou sem Tabela) o ícone do modo não aparece e a tela abre no modo permitido. Vendedor em "Todos"
  continua vendo só o que o escopo dele permite.
- **Cobertura automatizada:** INT `FunilOpcoesTests.Funil_precisa_de_ao_menos_uma_visualizacao`,
  `EscopoNegociosTests` (escopos Próprios, Equipe e Todos); VIT `formatacao.spec.ts` e `aceiteComercial.spec.ts` (novo,
  filtro por responsáveis do recorte); E2E `negocios.e2e.ts` "vê o que criou e não vê o negócio do admin" e
  `funis.e2e.ts` "não vê o funil restrito a outro usuário". A troca de visões e "Todos os funis": manual (só tela).

#### COM-NEG-03 Mover de etapa e regras de movimentação
- **Objetivo:** avançar o negócio de etapa e ver o funil recusar o que ele proíbe.
- **Pré-condições:** funil com **Proibir retorno de etapa** e outro com **Exigir passar por todas as etapas** (ver
  COM-FUN-02); negócios abertos neles.
- **Passos:** 1. No quadro, arraste um card para a etapa seguinte. 2. Abra o menu ⋮ de outro card e escolha **Mover
  para…** e uma etapa. 3. No detalhe do negócio, clique outra etapa na barra de etapas. 4. No funil que proíbe
  retorno, tente voltar uma etapa. 5. No funil que exige todas as etapas, tente pular uma. 6. Na etapa que tem item
  obrigatório de checklist pendente, tente avançar; depois marque o item na aba **Checklist** e avance.
- **Resultado esperado:** movimentos válidos mudam o card e o toast diz "Negócio movido para "Etapa".". Os proibidos
  ficam como estavam, com a mensagem do servidor: "Este funil não permite retornar o negócio para uma etapa anterior
  (de "A" para "B")." e "Este funil exige passar por todas as etapas: não é possível pular de "A" para "B".". Item
  obrigatório pendente: "Conclua os itens obrigatórios da etapa X: ...". O contador "N dias na etapa" recomeça em 0.
  Etapa de outro funil é recusada: "A etapa informada não pertence ao funil selecionado.".
- **Cobertura automatizada:** INT `ProdutosFunisTests.Funil_que_proibe_retorno_nao_deixa_voltar_etapa`,
  `Funil_que_exige_todas_as_etapas_nao_deixa_pular`, `Etapa_de_outro_funil_e_recusada`;
  `FunilOpcoesTests.EtapaDesde_nasce_com_o_negocio_e_so_muda_quando_a_etapa_muda`; `AceiteNegociosTests.Item_obrigatorio_do_checklist_trava_a_etapa_e_aparece_nas_pendencias_do_ganho_ate_ser_marcado`
  (novo); `ChecklistCamposTests`; E2E `regras-checklist.e2e.ts` "item do checklist ligado a campo...". Arrastar e menu
  ⋮: manual.

#### COM-NEG-04 Detalhe do negócio: indicadores, responsável e colaboradores
- **Objetivo:** ler o estado do negócio no cabeçalho e trocar o responsável.
- **Pré-condições:** negócio aberto com etapa de prazo curto (ex.: 2 dias), uma atividade futura e outra atrasada.
- **Passos:** 1. Abra o negócio pelo título do card e **Abrir completo**, ou por `/negocios/{id}`. 2. Leia a faixa
  de "Próxima atividade". 3. Clique no lápis ao lado de **Responsável**, escolha outro usuário. 4. Em
  **Colaboradores**, clique **Editar**, busque um usuário e confirme. 5. Entre como esse colaborador.
- **Resultado esperado:** a faixa mostra "Próxima atividade: título · data", "N dias na etapa" e, passado o prazo,
  "Prazo da etapa vencido" em vermelho, mais "N dias sem movimentação" ou "Movimentado hoje". Sem atividade futura:
  "Nenhuma atividade marcada para este negócio." O toast diz "Responsável atualizado.". Quem deixou de ser
  responsável deixa de ver o negócio (se o escopo é Próprios); o colaborador passa a ver e editar. Responsável
  inexistente: "O responsável informado não existe.".
- **Cobertura automatizada:** INT `AceiteBriefingIndicadoresTests.Indicadores_mostram_dias_na_etapa_prazo_vencido_proxima_atividade_e_atrasadas`,
  `Indicadores_de_negocio_dentro_do_prazo_sem_atividade_ficam_sem_vencido_e_sem_proxima`,
  `Indicador_de_negocio_ganho_nao_tem_prazo_vencido`, `Indicadores_ignoram_negocio_que_o_usuario_nao_ve_e_limitam_a_consulta`
  (todos novos); `AceiteNegociosTests.Trocar_o_responsavel_passa_o_negocio_para_a_carteira_do_outro` (novo);
  `EscopoNegociosTests.Colaborador_passa_a_ver_e_editar_o_negocio`; `SaudeNegocioTests` (pontos da saúde). A leitura da
  faixa na tela: manual.

#### COM-NEG-05 Ganhar um negócio
- **Objetivo:** ganhar o negócio, e ver o sistema apontar o que falta.
- **Pré-condições:** funil com **Exigir contato principal**, **Exigir produtos** e **Ganhar só na última etapa**
  ligados; um negócio sem contato, sem produto e na primeira etapa; outro completo.
- **Passos:** 1. Abra o negócio incompleto e clique **Ganhar**. 2. Leia a lista "Antes de ganhar, resolva:". 3. Resolva
  cada item (defina o contato principal, adicione um produto na aba **Produtos**, mova para a última etapa). 4. Clique
  **Ganhar** de novo e **Marcar como ganho**. 5. Em um negócio sem exigências, faça o mesmo pelo painel lateral do card.
- **Resultado esperado:** com pendência, o botão **Marcar como ganho** fica desabilitado e a lista cita: "Defina o
  contato principal do negócio.", "Adicione ao menos um produto ao negócio." e "Este funil só permite ganhar na última
  etapa ("X").". Resolvidas as pendências, o negócio vira Ganho (selo verde, data de fechamento preenchida) e o card
  sai das colunas abertas. Pela API, ganhar com pendência devolve 422 "Não é possível ganhar este negócio. ...". Em
  funil com regra de aprovação aparece **Solicitar aprovação**.
- **Cobertura automatizada:** E2E `negocios.e2e.ts` "ganha pelo painel lateral do card"; `funis.e2e.ts` "ganhar fora
  da última etapa mostra a pendência"; `aprovacao-negocio.e2e.ts` "negócio pede aprovação no ganhar e, aprovado, pode
  ser ganho"; INT `FechamentoNegocioTests.Vendedor_ganha_o_seu_negocio`, `Funil_que_exige_produtos_bloqueia_ganho_sem_itens`,
  `FunilRegrasTests.Ganhar_so_na_ultima_etapa`, `AceiteNegociosTests.Item_obrigatorio_do_checklist...` (novo);
  `Negocios/ValidadorGanharNegocioTests` (pendências de contato, produto e cliente).

#### COM-NEG-06 Perder com motivo
- **Objetivo:** perder o negócio escolhendo o motivo certo do funil.
- **Pré-condições:** motivo de perda "Preço" válido para todos os funis e outro motivo restrito a um funil; funil
  com **Exigir motivo da perda**.
- **Passos:** 1. No negócio, clique **Perder**. 2. Clique **Marcar como perdido** sem escolher motivo. 3. Abra
  **Motivo da perda**: confira a lista. 4. Escolha "Preço" e confirme. 5. Em outro funil, abra a lista de motivos.
- **Resultado esperado:** sem motivo aparece "Escolha o motivo da perda."; o servidor também recusa ("Este funil exige
  informar o motivo da perda."). A lista mostra só os motivos do funil e os sem funil; o motivo restrito a outro funil
  não aparece. Feito, o negócio fica Perdido, o cabeçalho mostra **Motivo da perda** e o toast diz "Negócio marcado
  como perdido.".
- **Cobertura automatizada:** E2E `funis.e2e.ts` "motivo de perda só aparece no funil dele"; INT
  `FechamentoNegocioTests.Perder_sem_motivo_em_funil_que_exige_da_422_e_com_motivo_perde`,
  `FunilRegrasTests.Motivo_de_outro_funil_nao_vale_e_motivo_sem_funil_vale_para_todos`.

#### COM-NEG-07 Reabrir e permissões de fechamento
- **Objetivo:** provar que só quem pode fecha e reabre, e que negócio fechado não anda.
- **Pré-condições:** negócio ganho ou perdido de um vendedor; um perfil com "pode ganhar/perder" desligado; um funil
  com **Permitir ganhar** ou **Permitir perder** desmarcado.
- **Passos:** 1. Entre como vendedor e abra o negócio fechado: não há botão **Reabrir**. 2. Tente mudar a etapa
  clicando na barra de etapas. 3. Entre como Gestor, abra o mesmo negócio e clique **Reabrir**. 4. Com o perfil sem
  fechamento, abra um negócio aberto. 5. No funil com **Permitir ganhar** desmarcado, abra um negócio.
- **Resultado esperado:** o vendedor não vê **Reabrir** (pela API recebe 403); as etapas ficam desabilitadas ("Reabra
  o negócio para mudar de etapa"). O Gestor reabre: o status volta ao padrão do funil, a data de fechamento e o
  motivo da perda somem. O perfil sem fechamento não vê **Ganhar** nem **Perder** (403 pela API). O funil sem "pode
  ganhar" esconde **Ganhar** e a API recusa: "O funil "X" não permite ganhar negócios.". Reabrir negócio aberto:
  "Este negócio já está aberto.". Mudança de etapa em negócio fechado: "Negócio fechado não muda de etapa nem de funil.
  Reabra o negócio antes.".
- **Cobertura automatizada:** INT `FechamentoNegocioTests.Vendedor_padrao_nao_reabre_e_gestor_reabre`,
  `Perfil_sem_ganhar_perder_recebe_403`, `Reabrir_negocio_aberto_da_422`, `Ganhar_duas_vezes_da_422`,
  `Perdido_nao_pode_ser_ganho_sem_reabrir`, `Patch_nao_muda_status_por_fora_das_acoes`;
  `FunilOpcoesTests.Ganhar_e_recusado_no_funil_que_nao_permite`, `Perder_e_recusado_no_funil_que_nao_permite_e_o_patch_de_status_continua_barrado`;
  `StatusPorFunilTests.Reabrir_volta_para_o_padrao_do_funil_e_ganhar_continua_valendo`;
  `AceiteNegociosTests.Negocio_fechado_nao_muda_de_etapa_ate_ser_reaberto` (novo). Botões na tela: manual.

#### COM-NEG-08 Remanejar para outro funil
- **Objetivo:** mover o negócio para outro funil, escolhendo a etapa.
- **Pré-condições:** funil de origem com remanejamento **Só para alguns funis** (lista com um destino) e outro com
  **Não permitir remanejar**.
- **Passos:** 1. Abra o negócio do funil de origem. 2. Clique no ícone de setas ao lado de **Funil** (dica "Mover para
  outro funil"). 3. Em **Funil de destino** escolha o funil; em **Etapa**, a etapa. 4. Clique **Mover negócio**.
  5. Abra um negócio do funil que não permite remanejar e clique no mesmo ícone.
- **Resultado esperado:** o toast diz "Negócio movido para o funil X." e o cabeçalho mostra o novo funil e a etapa.
  Só os funis da lista aparecem. No funil sem remanejamento a janela explica: "O funil "X" não permite remanejar
  negócios para outro funil.". Pela API: perfil sem a permissão recebe "Seu perfil não pode remanejar negócios para
  outro funil." e funil sem acesso, "Você não tem acesso ao funil de destino.". O status passa para o padrão do novo
  funil se o atual não existir lá, e o checklist obrigatório da etapa de origem vale.
- **Cobertura automatizada:** E2E `funis.e2e.ts` "move o negócio para outro funil pelo detalhe"; INT
  `FunilRegrasTests.Remanejar_so_para_os_funis_da_lista`, `Funil_que_nao_permite_remanejar_segura_o_negocio`,
  `Perfil_sem_permissao_de_remanejar_recebe_403_e_ainda_move_de_etapa`, `Nao_remaneja_para_funil_sem_acesso`;
  `StatusPorFunilTests.Remanejar_troca_para_o_padrao_do_novo_funil_so_se_o_status_nao_existe_la`;
  `FunilOpcoesTests.EtapaDesde_renova_na_automacao_de_mover_etapa_e_no_remanejamento_de_funil`.

#### COM-NEG-09 Etiquetas no negócio
- **Objetivo:** marcar e desmarcar etiquetas do negócio.
- **Pré-condições:** etiqueta "VIP" cadastrada para negócios (Configurações > Opções pré-cadastradas > Etiquetas).
- **Passos:** 1. No quadro, clique no título do card (abre o painel lateral). 2. Em **Etiquetas**, clique **Editar**.
  3. Clique na etiqueta "VIP" e em **Salvar**. 4. Repita e desmarque. 5. Como vendedor, tente em um negócio de
  outro vendedor (por exemplo, pela lista Todos).
- **Resultado esperado:** a etiqueta aparece no card e no painel; desmarcar a tira. Um painel sem etiquetas mostra
  "Sem etiquetas." e, se a empresa não tem etiquetas de negócio, "Nenhuma etiqueta para negócios (Configurações →
  Etiquetas).". Negócio que o usuário não pode editar: 403; que ele nem vê: 404.
- **Cobertura automatizada:** INT `MetasEtiquetasTests.Vendedor_etiqueta_o_seu_negocio`,
  `Etiquetar_negocio_fora_do_escopo_de_edicao_da_403`, `Etiquetar_negocio_invisivel_da_404`;
  `InteracoesMarcadoresAutomacaoTests.Etiqueta_fora_da_entidade_e_recusada_pela_tela`. Painel lateral: manual.

#### COM-NEG-10 "Não lidos", "Com novidades" e campos do card
- **Objetivo:** destacar negócios que outra pessoa mexeu e personalizar o card.
- **Pré-condições:** funil com **Destacar negócios com atualização não lida**; negócio do Carlos; campos
  personalizados de negócio.
- **Passos:** 1. Como admin, edite um negócio do Carlos (por exemplo, o valor). 2. Entre como Carlos e abra
  **Negócios**: veja o ponto no card. 3. Clique **Com novidades**. 4. Abra o negócio. 5. Volte ao quadro. 6. Em
  Funis, **Personalizar card**, adicione dois campos, mude a ordem e salve.
- **Resultado esperado:** o card tem o ponto ("Atualização não lida") e o botão **Com novidades** mostra a contagem
  e filtra só esses negócios. Abrir o negócio apaga o ponto na hora; quem fez a alteração não é marcado. No funil sem
  a opção nada é marcado. O card passa a mostrar os campos escolhidos, na ordem, no máximo 6; campo personalizado
  sem valor não aparece. **Voltar ao card padrão** restaura os seis campos de sempre.
- **Cobertura automatizada:** INT `FunilNaoLidosTests.Fica_nao_lido_para_o_responsavel_quando_outro_altera_some_ao_abrir_e_nao_marca_quem_alterou`,
  `Colaborador_tambem_recebe_o_nao_lido_e_o_funil_sem_a_opcao_nunca_marca`,
  `Campos_do_card_sao_gravados_em_ordem_e_validados`, `Valores_dos_campos_do_card_vem_numa_consulta_so_e_respeitam_o_escopo`;
  VIT `camposCard.spec.ts` e `aceiteComercial.spec.ts` (novo, filtro por ids de "Com novidades"). O ponto no card e o
  botão: manual.

### Funis (Configurações > Geral > Funis)

#### COM-FUN-01 Quem vê o funil
- **Objetivo:** restringir um funil a pessoas, equipes ou perfis.
- **Pré-condições:** admin; usuária vendedora "Vendedora E2E" ou Carlos.
- **Passos:** 1. Configurações > **Funis**; escolha o funil. 2. Em **Quem pode ver este funil**, marque o Carlos em
  **Usuários**. 3. **Salvar**. 4. Entre como Wania (não marcada) e abra **Negócios**. 5. Entre como Carlos.
- **Resultado esperado:** o texto do bloco passa a dizer "Só quem está marcado abaixo ... vê o funil". Wania não vê
  o funil no seletor e a API recusa criar negócio nele ("Você não tem acesso a este funil."), mas continua vendo
  negócios de que é responsável ou colaboradora. Carlos vê. O Admin vê sempre. A liberação vale na hora, sem sair
  da sessão. Ninguém marcado = todos veem.
- **Cobertura automatizada:** E2E `funis.e2e.ts` "restringe quem vê, ganhar só na última etapa e remanejamento por
  lista" e "não vê o funil restrito a outro usuário"; INT `FunilRegrasTests.Funil_restrito_a_usuarios_some_para_os_outros`,
  `Responsavel_e_colaborador_continuam_vendo_o_negocio_no_funil_restrito`, `Funil_liberado_por_equipe_e_por_perfil`,
  `Nao_cria_negocio_em_funil_sem_acesso`, `Liberar_o_funil_vale_na_hora`.

#### COM-FUN-02 Opções do funil: ganhar, perder, propostas, mesclar, visualizações
- **Objetivo:** ligar e desligar o que o funil permite.
- **Pré-condições:** admin; um funil de teste com negócios.
- **Passos:** 1. No editor do funil, desmarque **Permitir gerar propostas** e salve; abra um negócio dele. 2. Desmarque
  **Pode mesclar negócios deste funil** e salve; abra um negócio. 3. Desmarque **Kanban** e salve; abra **Negócios**
  com esse funil. 4. Desmarque **Kanban** e **Tabela** e tente salvar. 5. Marque **Proibir retorno de etapa**,
  **Exigir todas as etapas** e **Ganhar só na última etapa** e teste como no COM-NEG-03 e COM-NEG-05.
- **Resultado esperado:** o negócio não mostra **Nova proposta** e a API recusa proposta ligada a ele; some o botão
  **Mesclar com…** e a API recusa a mesclagem; a tela de negócios abre na Tabela, sem o ícone de troca de modo;
  salvar sem nenhuma visualização dá "Marque ao menos uma visualização (Kanban ou Tabela)." (e a API também recusa).
  Um funil novo nasce com tudo permitido. Opções de ganhar e perder: ver COM-NEG-07.
- **Cobertura automatizada:** INT `FunilOpcoesTests.Funil_novo_pode_tudo_por_padrao_e_as_opcoes_desligadas_ficam_gravadas`,
  `Proposta_ligada_a_negocio_de_funil_que_nao_permite_e_recusada`, `Funil_precisa_de_ao_menos_uma_visualizacao`,
  `Automacoes_de_ganhar_perder_e_alterar_status_respeitam_as_opcoes_do_funil`; `MesclagemTests.Funil_que_nao_permite_mesclar_recusa_e_liberar_vale_na_hora`,
  `Funil_novo_permite_mesclar_por_padrao`. Esconder botões e o modo da tela: manual.

#### COM-FUN-03 Motivos de perda e status de andamento por funil
- **Objetivo:** valer motivos e status diferentes em cada funil.
- **Pré-condições:** admin; dois funis.
- **Passos:** 1. Configurações > Opções pré-cadastradas > **Motivos de perda** > **Novo**. 2. Em **Nome**, digite
  "Concorrente local"; em **Vale para os funis** marque só o Funil A; **Salvar**. 3. Abra **Perder** em um negócio do
  Funil A e em um do Funil B. 4. Em Funis, no bloco **Status dos negócios** do Funil A, marque **Usar status
  próprios neste funil**, **Adicionar status**, defina o **Padrão** e **Salvar status**. 5. Crie um negócio no Funil
  A e abra o detalhe. 6. Mova o negócio para o Funil B (COM-NEG-08).
- **Resultado esperado:** a linha do motivo mostra o funil. Só o Funil A oferece "Concorrente local"; um motivo sem
  funil marcado vale para todos. A API recusa motivo de outro funil ("O motivo "X" não vale para o funil deste
  negócio."). O negócio novo nasce no status padrão do Funil A; o seletor de status do cabeçalho (só com mais de um
  status de andamento) oferece só os status do funil; status de fora dá "O status "X" não está disponível no funil
  "Y"." Funil sem configuração aceita todos os status.
- **Cobertura automatizada:** E2E `funis.e2e.ts` "motivo de perda só aparece no funil dele"; INT
  `FunilRegrasTests.Motivo_de_outro_funil_nao_vale_e_motivo_sem_funil_vale_para_todos`,
  `Motivo_com_funil_inexistente_e_recusado_e_edicao_troca_os_funis`; `StatusPorFunilTests` (7 testes: padrão ao
  criar, status fora do funil recusado, funil sem configuração, remanejar, reabrir, automação, lista do funil). O
  bloco de status na tela: manual.

#### COM-FUN-04 Formulários por funil
- **Objetivo:** usar um formulário de negócio e um formulário rápido próprios do funil.
- **Pré-condições:** dois formulários de negócio criados em Configurações > Campos e formulários.
- **Passos:** 1. No editor do funil, em **Formulário do negócio** escolha um formulário e em **Formulário rápido
  (novo negócio)** escolha outro; **Salvar**. 2. Em **Negócios**, clique **Criar**. 3. Abra um negócio do funil e veja
  a aba **Dados**.
- **Resultado esperado:** o "Novo negócio" pede os campos do formulário rápido (obrigatórios marcados com \*); a aba
  Dados mostra os campos e seções do formulário do funil. Funil sem escolha usa o padrão ("Nenhum: só título, cliente,
  valor e etapa" no rápido).
- **Cobertura automatizada:** E2E `formularios.e2e.ts` "editor do funil escolhe os formulários de negócio" e "novo
  negócio pede os campos do formulário rápido e a aba Dados segue o formulário do funil"; INT `FormulariosTests`
  (documento 03 de aceite, campos e formulários).

#### COM-FUN-05 Prazo da etapa, gatilho "Vencido" e "Configurar automações"
- **Objetivo:** marcar negócios parados além do prazo e automatizar a ação.
- **Pré-condições:** admin; etapa "Proposta" com **Expira em** 2 dias (digite `2` e saia do campo); um negócio que
  entrou na etapa há mais de 2 dias.
- **Passos:** 1. No editor do funil, na linha da etapa, digite `2` em **Expira em ... dias**. 2. Clique no ícone
  **Configurar automações** da etapa. 3. Em Automações, crie uma regra de negócio com gatilho **Vencido** e uma ação
  (ex.: Criar tarefa). 4. Abra o negócio atrasado e olhe a faixa de próximo passo e o card no quadro.
- **Resultado esperado:** o clique no ícone abre Automações com a etapa já escolhida. O negócio mostra "N dias na
  etapa · Prazo da etapa vencido" no detalhe e no card. A automação **Vencido** roda uma vez por entrada na etapa e
  só para negócio aberto com prazo (não repete em cada varredura). Prazo vazio ou 0 desliga. Valor negativo ou
  decimal é recusado: "Dias para expirar deve ser um número inteiro maior ou igual a zero.".
- **Cobertura automatizada:** INT `FunilOpcoesTests.Vencido_sai_uma_vez_por_entrada_na_etapa_e_so_para_negocio_aberto_com_prazo`,
  `Gatilho_Vencido_aceita_automacao_de_negocio_e_roda_com_filtro_por_etapa`, `Regras_puras_do_prazo_da_etapa`,
  `Etapa_mudou_filtra_pela_etapa_de_destino_com_o_campo_EtapaId`; `AceiteBriefingIndicadoresTests.Indicadores_mostram_dias_na_etapa...`
  (novo). O atalho **Configurar automações** (navegação): manual.

#### COM-FUN-06 Aparência e textos do funil, janela do produto, tela cheia e usuário de automação
- **Objetivo:** adaptar o funil ao vocabulário da empresa e ligar os extras.
- **Pré-condições:** admin.
- **Passos:** 1. No editor, em **Aparência e textos**, digite "Projeto" (singular) e "Projetos" (plural), escolha
  **Masculino (o, um)**, um **Ícone**, uma **Cor do funil**, **Texto do botão de ganhar** = "Fechar" e **Texto do
  botão de perder** = "Cancelar". **Salvar**. 2. Abra Negócios com esse funil e o detalhe. 3. Marque **Abrir a janela
  do produto ao adicionar** e adicione um produto na aba **Produtos**. 4. Marque **Executar automações com o usuário
  de automação**, dispare uma automação e veja o **Histórico**.
- **Resultado esperado:** títulos, botão do topo, avisos e modais falam "Projeto/Projetos" (o menu continua
  "Negócios") e os botões viram **Fechar** e **Cancelar** com as cores escolhidas; os status Ganho e Perdido não mudam.
  Só singular sem plural: "Informe o nome no singular e no plural, ou deixe os dois em branco.". Cor fora de
  `#RRGGBB` e ícone fora da lista são recusados pelo servidor. Com a janela ligada, escolher o produto abre o item
  (quantidade, desconto, preço). As alterações da automação saem como "Usuário de automação".
- **Cobertura automatizada:** INT `FunilAparenciaTests` (5 testes), `FunilNaoLidosTests.Automacao_assina_como_usuario_de_automacao_so_quando_o_funil_pede`,
  `Opcoes_do_funil_nascem_desligadas_e_sao_gravadas`; VIT `textosFunil.spec.ts`. Aparência e janela do item na tela:
  manual.

### Clientes e contatos

#### COM-CLI-01 Cadastrar cliente, buscar e consultar CNPJ
- **Objetivo:** cadastrar cliente com ajuda da Receita e achá-lo na busca.
- **Pré-condições:** Carlos logado; internet no servidor para o CNPJ; um CNPJ real.
- **Passos:** 1. Menu **Clientes** > **Novo**. 2. Preencha **Nome**. 3. No campo Documento digite o CNPJ e saia do campo.
  4. Confira os dados preenchidos e clique **Criar**. 5. Busque pelo nome em "Buscar por nome ou email...". 6. Digite um
  CNPJ inválido.
- **Resultado esperado:** aparece "Buscando dados do CNPJ…" e depois "Dados preenchidos pela Receita (situação: ...).
  Confira antes de criar." Só campos vazios são preenchidos. Com CNPJ inválido nada é consultado. O cliente aparece na
  busca; clicar na linha abre `/clientes/{id}` com as abas Dados, Contatos, Negócios, Propostas, Atividades e
  Histórico. O Carlos é o responsável. O Carlos não exclui cliente.
- **Cobertura automatizada:** E2E `clientes.e2e.ts` "cria pelo formulário, acha na busca e abre o detalhe" e "cria
  cliente e fica como responsável"; INT `CnpjTests` (7 testes: dígitos, 400 sem consultar, 404, 502, exige login),
  `ClientesContatosAtividadesTests.Vendedor_cria_cliente_e_fica_como_responsavel`, `Vendedor_nao_exclui_cliente`. A
  consulta real à Receita: manual (depende da BrasilAPI no ar).

#### COM-CLI-02 Nome ou CNPJ repetido
- **Objetivo:** não duplicar cliente sem querer.
- **Pré-condições:** cliente "Mercado Central" já cadastrado, com CNPJ.
- **Passos:** 1. **Novo** cliente com o mesmo nome. 2. Clique **Criar** e leia o aviso; cancele. 3. Repita e confirme.
  4. **Novo** cliente com o mesmo CNPJ escrito de outro jeito (com e sem pontos).
- **Resultado esperado:** o aviso diz "Já existe um cliente chamado "Mercado Central" (nº N)." e pede confirmação;
  cancelando, nada é gravado; confirmando, o repetido é criado. O CNPJ repetido é bloqueado sempre, qualquer que seja
  a formatação.
- **Cobertura automatizada:** E2E `clientes.e2e.ts` "nome repetido pede confirmação antes de salvar"; INT
  `ClientesContatosAtividadesTests.Cliente_com_nome_repetido_pede_confirmacao`,
  `Cliente_com_cnpj_repetido_e_bloqueado_mesmo_formatado_diferente`.

#### COM-CLI-03 Detalhe, resumo, colaboradores e contatos do cliente
- **Objetivo:** ver a situação comercial do cliente de uma vez e dividir o cuidado com colegas.
- **Pré-condições:** cliente com 2 negócios abertos, uma atividade feita e outra marcada, e um contato.
- **Passos:** 1. Abra o cliente. 2. Leia o **Resumo do cliente** no cabeçalho. 3. Clique **Novo negócio**. 4. Em
  **Colaboradores** clique **Editar**, busque "Wania" e salve. 5. Aba **Contatos**: crie um contato. 6. Aba
  **Dados** > **Editar**, mude o telefone e **Salvar**.
- **Resultado esperado:** o resumo mostra o responsável, os negócios abertos com o valor em aberto, "Última atividade:
  há N dias" e a "Próxima atividade". **Novo negócio** abre a janela já com o cliente. Colaboradores só aceitam
  usuários ativos da empresa; a Wania passa a ver o cliente. O contato aparece na lista; o toast diz "Dados
  salvos.". A lista de clientes e o cabeçalho mostram os negócios abertos. Cliente que não existe: "Cliente não
  encontrado".
- **Cobertura automatizada:** E2E `clientes.e2e.ts` "lista e cabeçalho mostram os negócios abertos e o Novo negócio
  já vem com o cliente", "edita os dados no detalhe", "cliente inexistente mostra aviso"; INT
  `ClientesResumoTests.Resumo_conta_negocios_abertos_e_as_atividades_do_cliente`,
  `ClientesContatosAtividadesTests.Colaboradores_do_cliente_aceitam_so_usuarios_ativos_da_empresa`,
  `Contato_e_criado_no_cliente_e_aparece_na_lista`, `Contato_de_outro_cliente_nao_vira_contato_principal_do_negocio`,
  `Contato_sem_cliente_valido_e_recusado`; VIT `reagendar.spec.ts` (texto "há N dias").

#### COM-CLI-04 Registrar interação no histórico
- **Objetivo:** anotar uma conversa no histórico do cliente.
- **Pré-condições:** admin ou vendedor com permissão de editar o cliente; tipos de interação cadastrados.
- **Passos:** 1. Abra um cliente e a aba **Histórico**. 2. Clique **Registrar interação**. 3. Clique **Salvar** sem
  texto. 4. Escolha o **Tipo**, deixe a **Data e hora** e digite o **Texto** "Conversa por telefone". 5. **Salvar**.
  6. Em **Tipo de registro**, filtre pelo tipo. 7. Clique no lixo (**Excluir interação**) e confirme.
- **Resultado esperado:** sem texto aparece "Escreva o texto da interação."; data no futuro dá "A data não pode estar no
  futuro.". Salvo, o toast diz "Interação registrada." e o item aparece na linha do tempo com o tipo e o texto. O
  filtro mostra só o tipo escolhido. Excluir pede confirmação e o toast diz "Interação excluída.". Só o autor ou o Admin
  edita e exclui; interação de automação não se mexe. O mesmo vale para contato e negócio.
- **Cobertura automatizada:** E2E `aceite-comercial.e2e.ts` "COM-CLI-04" (novo); INT
  `PendenciasTecnicasLote3Tests.Interacao_manual_aparece_na_timeline_com_o_tipo_e_o_texto`,
  `Interacao_vale_para_cliente_e_recusa_dados_invalidos`, `Interacao_so_o_autor_ou_o_administrador_edita_e_exclui`,
  `Interacao_exige_ver_o_registro_e_nao_mexe_em_registro_de_automacao_nem_de_outro_registro`;
  `InteracoesMarcadoresAutomacaoTests.Cadastro_de_tipos_de_interacao_cria_edita_troca_o_padrao_e_exclui_movendo_os_registros`.

#### COM-CLI-05 Duplicados e mesclagem
- **Objetivo:** juntar dois cadastros do mesmo cliente sem perder os vínculos.
- **Pré-condições:** admin; dois clientes com o mesmo nome ou CNPJ, cada um com um negócio e um contato.
- **Passos:** 1. Configurações > Gestão de dados > **Duplicados**. 2. Escolha clientes e o critério (**Mesmo
  CNPJ/CPF**, **Mesmo nome**, **Mesmo e-mail**, **Mesmo telefone**). 3. No grupo, clique **Mesclar** no segundo
  registro. 4. Na janela "Mesclar cliente", use **Trocar qual fica**, escolha campo a campo e confirme com
  **Mesclar**. 5. Abra o cliente que ficou. 6. Repita com contatos e, na tela de um negócio, com **Mesclar com…**.
- **Resultado esperado:** a janela mostra só os campos diferentes ("Mostrar campos iguais" mostra o resto). Depois de
  mesclar, o cliente que ficou tem os negócios, contatos e propostas dos dois, sem repetir; o que saiu fica inativo; o
  Histórico registra a mesclagem. Quem não tem a permissão "Mesclar" vê "Seu perfil não pode mesclar clientes nem
  contatos." Negócios de funis diferentes ou de funil que não permite não se mesclam.
- **Cobertura automatizada:** INT `MesclagemTests` (15 testes: clientes, negócios, contatos, escolha campo a campo,
  varredura, permissões e funil); VIT nenhum. A tela de Duplicados e a janela de comparação: manual (sem E2E; ver
  lacunas).

### Atividades

#### COM-ATI-01 Criar atividade
- **Objetivo:** marcar uma atividade com data, responsável e vínculo.
- **Pré-condições:** Carlos logado; cliente e negócio existentes.
- **Passos:** 1. Menu **Atividades** > **Nova atividade**. 2. Clique **Criar** sem título. 3. Digite o **Título \***
  "Reunião de proposta". 4. Escolha o **Tipo** (grupo de botões com ícone). 5. Confira **Vencimento** e **Hora** pré-preenchidos. 6. Em
  **Vínculo**, busque o cliente e escolha. 7. Salve. 8. Abra a atividade e troque o vínculo para um negócio.
- **Resultado esperado:** sem título aparece "Informe um título.". Vencimento e hora vêm na próxima hora cheia
  (depois das 23h, amanhã às 09:00). O **Responsável** é o Carlos. Só um vínculo existe por vez: ao escolher outro, o
  anterior sai. A atividade aparece na lista, no calendário e na aba Atividades do cliente. Responsável ou tipo
  inexistente: o servidor recusa ("O responsável informado não existe.").
- **Cobertura automatizada:** E2E `atividades.e2e.ts` "cria reunião com cliente e vencimento", "título vazio não
  salva", "edita e exclui"; INT `ClientesContatosAtividadesTests.Atividade_criada_fica_com_o_vendedor_e_pode_ser_concluida`,
  `Atividade_com_responsavel_inexistente_e_recusada`; VIT `datas.spec.ts` (hora de entrada). O horário padrão:
  manual (regra dentro do formulário, sem teste de unidade; ver lacunas).

#### COM-ATI-02 Lista, concluir e reagendar
- **Objetivo:** tratar as atividades do dia em lote.
- **Pré-condições:** pelo menos 3 atividades abertas do Carlos.
- **Passos:** 1. Em **Atividades**, filtre por **Filtrar por tipo** e **Filtrar por vínculo**. 2. Na linha, clique
  o botão de concluir (`Concluir título`); abra a seção **Concluídas**. 3. Em outra linha abra o menu **Reagendar** e escolha **Amanhã**. 4. Marque duas caixas de
  seleção, abra **Ações nas selecionadas** e clique **Concluir**. 5. Filtre **Meus**/**Todos**.
- **Resultado esperado:** o toast diz "Atividade concluída." ou "N atividades concluídas.", "Atividade reagendada para
  ...". A atividade concluída sai da lista de abertas e aparece nas concluídas. O vencimento reagendado muda, mantém
  a hora e a atividade segue pendente. O Carlos só vê e conclui as próprias.
- **Cobertura automatizada:** E2E `atividades.e2e.ts` "conclui pela lista e aparece nas concluídas", "reagenda pela
  linha e conclui várias selecionadas", "não vê a atividade do admin", `tipos-atividade.e2e.ts` "filtro por tipo na
  lista de atividades"; INT `AceiteNegociosTests.Reagendar_muda_so_o_vencimento_e_concluir_varias_marca_todas_como_feitas`
  (novo), `ClientesContatosAtividadesTests.Vendedor_ve_e_conclui_so_as_proprias_atividades`; VIT
  `reagendar.spec.ts` (atalhos Amanhã e Próxima semana).

#### COM-ATI-03 Calendário
- **Objetivo:** ver e mover as atividades no calendário.
- **Pré-condições:** atividades em dias diferentes.
- **Passos:** 1. Em **Atividades** clique **Calendário**. 2. Alterne **Mês**, **Semana** e **Dia**. 3. Use **Período
  anterior**, **Hoje** e **Próximo período**. 4. Arraste uma atividade para outro dia. 5. No modo Dia, clique **Nova
  atividade neste dia**.
- **Resultado esperado:** o mês começa no domingo e fecha semanas inteiras; a semana tem 7 dias; o Dia mostra um dia
  só, com o título completo (ex.: "Sexta-feira, 15 de maio de 2026") e "Nenhuma atividade neste dia." quando vazio. Ao
  soltar a atividade em outro dia, o vencimento muda e o toast diz "Atividade reagendada.". O formulário novo abre
  com o dia escolhido.
- **Cobertura automatizada:** E2E `atividades.e2e.ts` "calendário mostra a atividade no dia"; VIT `datas.spec.ts`
  (mês e semana) e `aceiteComercial.spec.ts` (visão Dia e título do dia; novo). Arrastar: manual.

#### COM-ATI-04 Tipos de atividade
- **Objetivo:** criar um tipo e usá-lo.
- **Pré-condições:** admin.
- **Passos:** 1. Configurações > Opções pré-cadastradas > **Tipos de atividade** > **Novo**: nome "Almoço", ícone
  `mdi-…`, cor. 2. Crie uma atividade com esse tipo. 3. Tente excluir o tipo em uso e o tipo padrão. 4. Entre como
  vendedor e abra **Nova atividade**.
- **Resultado esperado:** o tipo aparece no formulário e no filtro. Tipo em uso ou padrão não se exclui (a tela diz
  quantas atividades usam). O vendedor lê os tipos no formulário, mas não acessa o cadastro. Ícone fora do padrão
  `mdi-…` é recusado. Marcar outro padrão desmarca o anterior. Relatórios agrupam pelo nome do tipo.
- **Cobertura automatizada:** E2E `tipos-atividade.e2e.ts` (4 testes); INT `TiposAtividadeTests` (9 testes).

#### COM-ATI-05 Adicionar à agenda
- **Objetivo:** levar a atividade para o Outlook ou o Google Agenda.
- **Pré-condições:** atividade com data.
- **Passos:** 1. Abra a atividade e clique **Adicionar à agenda**. 2. Abra o arquivo baixado. 3. Em **Minha conta**,
  use **Gerar link da agenda** e assine no Google Agenda ("Do URL") ou no Outlook ("Assinar da Web").
- **Resultado esperado:** baixa `atividade-N.ics` com título, data e link para o registro; o calendário mostra o
  evento. O link assinado traz só as atividades do dono, respeita o fuso da conta e pode ser revogado ("Revogar"): o
  link antigo passa a dar 404. O botão só existe em atividade já salva e com data.
- **Cobertura automatizada:** INT `IntegracoesProntasTests.Atividade_individual_vira_ics_com_link_para_o_registro`,
  `Agenda_ics_e_valido_traz_so_as_atividades_do_dono_e_o_token_revogado_da_404`, `Agenda_aplica_o_fuso_da_conta`.
  Abrir o arquivo no aplicativo de calendário: manual.

### Resumo: briefing e radar

#### COM-BRI-01 Briefing do dia e recortes
- **Objetivo:** abrir o sistema de manhã e saber o que pede atenção.
- **Pré-condições:** Carlos logado; módulo Ast ligado; ao menos um negócio aberto, uma atividade atrasada, uma
  atividade de hoje e um negócio parado há mais de 30 dias, sem atividade e com a previsão de fechamento vencida
  (juntos, esses três sinais tiram 65 pontos e levam a saúde abaixo de 45%).
- **Passos:** 1. Menu **Resumo**. 2. Leia as frases do **Ast** e os quatro números. 3. Confira o **Radar do dia**.
  4. Clique em **Minha equipe** e em **Todos** no grupo "Recorte do briefing". 5. Entre como admin e compare **Meus** e
  **Todos**. 6. Clique num item do radar.
- **Resultado esperado:** o primeiro texto é "Você tem N negócios abertos somando R$ X." (equipe: "Sua equipe tem",
  todos: "A empresa tem"), seguido de frases como "N atividades estão atrasadas: comece por elas.", "N atividade vence
  hoje." e de um negócio em risco com o motivo. Os quatro números são **Negócios abertos** (com o valor), **Atividades
  hoje** (com as atrasadas), **Propostas vencendo** (próximos 7 dias) e **Em risco** (saúde abaixo de 45%). O radar
  lista até 12 itens com nível de risco (vermelho) ou atenção, e o detalhe: "Venceu em dd/MM", "Hoje às HH:mm",
  "cliente · saúde N% · motivo". Item vazio: "Nada pendente no radar. Bom momento para prospectar." O Carlos não vê, em
  nenhum recorte, a atividade de outro vendedor; o admin vê tudo em **Todos** e só o que é dele em **Meus**. Clicar
  no item abre o negócio (ou `/atividades`, ou a proposta).
- **Cobertura automatizada:** INT `AceiteBriefingIndicadoresTests.Briefing_conta_negocios_e_atividades_e_monta_o_radar_com_nivel_e_destino`,
  `Briefing_respeita_o_recorte_e_nao_mostra_o_que_o_usuario_nao_ve`, `Briefing_exige_login` (novos);
  `AstTests.Rotas_do_ast_sao_livres_e_o_controller_decide`; `SaudeNegocioTests`. A frase das propostas vencendo e a
  parte visual do Resumo: manual (propostas vencendo não têm teste de briefing; ver lacunas).

#### COM-BRI-02 Concluir e reagendar pelo radar
- **Objetivo:** tratar a atividade atrasada sem sair do Resumo.
- **Pré-condições:** Carlos com uma atividade atrasada no radar.
- **Passos:** 1. Em **Resumo**, no **Radar do dia**, clique **Concluir** na atividade atrasada. 2. Em outra atividade,
  abra **Reagendar** e escolha **Amanhã** (a data aparece ao lado).
- **Resultado esperado:** o toast diz "Atividade concluída." e o item sai do radar; o número de atrasadas cai em 1. Ao
  reagendar, o toast diz "Atividade reagendada para ..." e o item muda de lugar. A atividade concluída não volta no
  briefing.
- **Cobertura automatizada:** E2E `aceite-comercial.e2e.ts` "COM-BRI-02" (novo); INT
  `AceiteBriefingIndicadoresTests.Atividade_concluida_pelo_radar_sai_do_radar_e_das_contagens` (novo); VIT
  `reagendar.spec.ts` (data dos atalhos). O reagendar pelo radar na tela: manual.

### Metas

#### COM-MET-01 Criar, acompanhar e excluir uma meta
- **Objetivo:** cadastrar a meta do mês e acompanhar o progresso.
- **Pré-condições:** admin ou gestor (quem pode criar metas).
- **Passos:** 1. Menu **Metas**; escolha o escopo **Empresa**. 2. **Nova meta**. 3. **Nome** "Meta do mês"; **Métrica**
  "Negócios criados"; **Alvo** 3; **Responsável** "Empresa inteira"; deixe **Início** e **Fim**. 4. **Salvar**. 5. No
  cartão, abra **Evolução e ranking**. 6. Clique no lápis (**Editar ...**) e mude o alvo. 7. Clique no lixo (**Excluir
  ...**) e **Excluir**.
- **Resultado esperado:** toast "Meta criada."; o cartão mostra o percentual, "X de 3", a barra de progresso (com a cor
  da meta, se houver) e a projeção ("No ritmo" ou "Abaixo do ritmo"). O ranking lista até 5 pessoas (meta de usuário
  não tem ranking). Editar dá "Meta atualizada.". Excluir dá "Meta excluída." e ela some do período. Sem meta no
  período: "Nenhuma meta neste período e filtro. Use Nova meta para criar.".
- **Cobertura automatizada:** E2E `aceite-comercial.e2e.ts` "COM-MET-01" (novo); INT
  `AceiteMetasTests.Editar_muda_o_alvo_e_excluir_tira_a_meta_do_progresso` (novo).

#### COM-MET-02 As cinco métricas fixas calculam certo
- **Objetivo:** conferir o realizado de cada métrica contra os negócios reais.
- **Pré-condições:** funil de teste com 3 negócios ganhos (um por vendedor), 1 aberto, atividades concluídas e
  propostas aprovadas; uma meta de cada métrica filtrada por esse funil.
- **Passos:** 1. Crie as metas **Valor ganho** (com **Moeda**), **Negócios ganhos**, **Negócios criados**,
  **Atividades concluídas** e **Propostas aprovadas**, todas com o **Funil** de teste. 2. Em **Metas**, escopo
  **Empresa**, compare cada realizado com a contagem manual. 3. Crie a mesma meta de **Negócios ganhos** para uma
  **Equipe** e para um **Usuário**.
- **Resultado esperado:** Valor ganho soma só os ganhos do período e da moeda (negócio sem moeda conta na moeda
  padrão; outra moeda fica fora); Negócios ganhos e criados contam só os do funil; Atividades concluídas contam as
  feitas no período, de negócios do funil; Propostas aprovadas ignoram pendentes e modelos. A meta de equipe soma só
  os membros; a de usuário, só ele (sem ranking). O percentual é realizado ÷ alvo.
- **Cobertura automatizada:** INT `MetasEtiquetasTests.Realizado_de_valor_ganho_soma_os_ganhos_na_moeda_da_meta`;
  `AceiteMetasTests.Negocios_ganhos_contam_por_empresa_por_equipe_e_por_usuario_e_o_ranking_so_vale_fora_do_usuario`,
  `Negocios_criados_contam_so_os_do_funil_da_meta`, `Atividades_concluidas_contam_so_as_concluidas_no_periodo_de_negocios_do_funil`,
  `Propostas_aprovadas_ignoram_pendentes_e_modelos` (novos).

#### COM-MET-03 Meta personalizada, prévia e cor
- **Objetivo:** medir algo que as cinco métricas não medem.
- **Pré-condições:** admin; um campo personalizado monetário no negócio.
- **Passos:** 1. **Nova meta**, **Métrica** "Personalizada". 2. Em **Conta**, escolha negócios; **Agregação** Soma;
  **Campo numérico**; **Campo de data do período**. 3. **Adicionar filtro** (por exemplo, etiqueta). 4. Olhe o quadro
  **Realizado atual**. 5. Escolha uma **Cor** e salve.
- **Resultado esperado:** a prévia calcula sem salvar ("Calculando...", depois "X de Y (Z%)"); antes de a definição
  estar completa aparece "Complete a definição para ver a prévia.". Meta monetária pede moeda. O cartão usa a cor
  escolhida. Média ignora registros sem valor; o período usa o fuso da conta.
- **Cobertura automatizada:** INT `MetasPersonalizadasTests` (9 testes: contagem, soma, média, campo monetário,
  fuso, atividades por tipo, definição inválida, prévia e catálogo); `AceiteMetasTests.Cor_valida_e_gravada_em_minusculas_e_meta_de_contagem_descarta_a_moeda`
  (novo); VIT `tipos.spec.ts`. O painel lateral com a prévia: manual.

#### COM-MET-04 Validações e permissões das metas
- **Objetivo:** provar que meta inválida é recusada e que vendedor só consulta.
- **Pré-condições:** admin e Carlos (vendedor).
- **Passos:** 1. Como admin, **Nova meta** e clique **Salvar** sem nome; depois com alvo 0; com fim antes do início;
  com **Valor ganho** sem moeda. 2. Como Carlos, abra **Metas**.
- **Resultado esperado:** a tela mostra "Informe o nome da meta.", "O alvo deve ser maior que zero." e "O fim deve ser
  posterior ao início."; o servidor repete as regras e acrescenta "Informe a moeda: a métrica Valor ganho é
  monetária.", "Usuário não encontrado.", "Funil não encontrado." e "A cor da meta deve ser um código no formato
  #RRGGBB.". Carlos vê o progresso, mas **Nova meta** devolve 403 (Meta: só ver) e editar e excluir também.
- **Cobertura automatizada:** INT `AceiteMetasTests.Meta_recusa_dados_invalidos_com_a_mensagem_certa` e
  `Vendedor_ve_o_progresso_mas_nao_cria_edita_nem_exclui_metas` (novos); `MetasEtiquetasTests.Meta_de_valor_sem_moeda_e_recusada`.
  As mensagens da tela: manual.

### Relatórios

#### COM-REL-01 Painel e gráfico
- **Objetivo:** montar um painel com gráficos.
- **Pré-condições:** gestor ou admin.
- **Passos:** 1. Menu **Relatórios** > **Novo**; **Nome** "Resultados do trimestre". 2. **Novo gráfico**; escolha negócios,
  **Contagem**, agrupado por **Etapa**; **Salvar**. 3. Clique **Atualizar dados** e **Apresentar**. 4. Renomeie o
  painel (**Renomear**), exclua um gráfico e, depois, o painel (**Excluir**).
- **Resultado esperado:** o gráfico mostra uma série por etapa e o total bate com a contagem na tela Negócios. O
  editor não deixa salvar incompleto. Painel e gráfico excluídos somem da lista. Gráfico de painel sem título é
  recusado ("Informe o título do gráfico."); largura fora de 1 a 4 também.
- **Cobertura automatizada:** E2E `relatorios.e2e.ts` "painel com gráfico de número bate com o total de negócios",
  "gráfico de barras e tabela agrupados por etapa", "editor não deixa salvar incompleto", "renomeia, exclui gráfico e
  exclui painel"; INT `AceiteRelatoriosTests.Painel_e_grafico_recusam_dados_invalidos`,
  `Reordenar_troca_a_ordem_e_excluir_o_painel_leva_os_graficos` (novos). Modo **Apresentar**: manual.

#### COM-REL-02 Painel privado e compartilhado
- **Objetivo:** controlar quem vê e quem altera o painel.
- **Pré-condições:** gestor Gil (cria), vendedor Carlos (consulta), admin.
- **Passos:** 1. Como gestor, crie um painel (aparece como "Só você vê"). 2. Como Carlos, abra **Relatórios**: o painel
  não está. 3. Como gestor, clique **Compartilhar** (vira "Compartilhado"). 4. Como Carlos, abra o painel e tente
  renomear, excluir ou criar painel. 5. Como admin, renomeie o painel do gestor. 6. Como gestor, clique **Tornar
  privado**.
- **Resultado esperado:** privado: só o criador e o admin veem (Carlos recebe 404 pelo endereço). Compartilhado: Carlos
  consulta e não vê os botões de alterar (403 pela API: "Somente o criador do painel ou um administrador pode
  alterá-lo." quando o perfil edita, ou a recusa do perfil quando não edita); o admin altera. Ao tornar privado, o
  painel some para Carlos.
- **Cobertura automatizada:** E2E `relatorios.e2e.ts` "vê o painel compartilhado só para consulta e não vê o privado";
  INT `AceiteRelatoriosTests.Painel_nasce_privado_e_so_o_criador_e_o_administrador_enxergam`,
  `Painel_compartilhado_aparece_para_todos_so_para_consulta`, `Voltar_a_privado_tira_o_painel_da_vendedora` (novos).

#### COM-REL-03 Os dados do gráfico respeitam o que cada pessoa vê
- **Objetivo:** garantir que o mesmo gráfico não vaza negócio de outro vendedor.
- **Pré-condições:** painel compartilhado com um gráfico de negócios por etapa; um funil com 1 negócio do Carlos e 2
  de outro vendedor.
- **Passos:** 1. Como admin, abra o painel e leia o total do funil. 2. Como Carlos, abra o mesmo painel.
- **Resultado esperado:** o admin vê 3; Carlos vê 1 (só o dele). O rótulo da série traz "Funil › Etapa".
- **Cobertura automatizada:** INT `AceiteRelatoriosTests.Dados_do_grafico_batem_com_os_negocios_e_respeitam_o_que_cada_usuario_ve`
  (novo); `TiposAtividadeTests.Relatorio_agrupa_e_filtra_pelo_tipo_com_o_nome_cadastrado`.

## 5. Matriz de cobertura

"X" = há teste automatizado que prova a regra do cenário. "Parte" = prova a regra, mas a tela (botão, arrastar, visual)
é conferida à mão. "Antes" mostra a situação no início desta rodada: **S** = coberto, **N** = faltava cobertura
razoável. Nos 28 cenários marcados S, nada foi alterado; os 7 marcados N (em negrito) ganharam teste.

| Cenário | INT | VIT | E2E | Manual (parte) | Antes |
|---|---|---|---|---|---|
| COM-NEG-01 Criar negócio | X | | X | | S |
| COM-NEG-02 Quadro e tabela | X | X | Parte | Troca de visões e "Todos os funis" | S |
| COM-NEG-03 Mover de etapa | X | | Parte | Arrastar e menu ⋮ | S |
| **COM-NEG-04 Detalhe e indicadores** | X | | | Leitura da faixa | **N** |
| COM-NEG-05 Ganhar | X | | X | | S |
| COM-NEG-06 Perder com motivo | X | | X | | S |
| COM-NEG-07 Reabrir e permissões | X | | | Botões na tela | S |
| COM-NEG-08 Remanejar | X | | X | | S |
| COM-NEG-09 Etiquetas | X | | | Painel lateral | S |
| COM-NEG-10 Não lidos e card | X | X | | Ponto e botão na tela | S |
| COM-FUN-01 Quem vê | X | | X | | S |
| COM-FUN-02 Opções do funil | X | | | Botões e modo na tela | S |
| COM-FUN-03 Motivos e status | X | | X | Bloco de status | S |
| COM-FUN-04 Formulários | X | | X | | S |
| COM-FUN-05 Prazo e Vencido | X | | | Atalho "Configurar automações" | S |
| COM-FUN-06 Aparência e extras | X | X | | Visual e janela do item | S |
| COM-CLI-01 Cadastro e CNPJ | X | | X | Consulta real à Receita | S |
| COM-CLI-02 Repetidos | X | | X | | S |
| COM-CLI-03 Detalhe e resumo | X | X | X | | S |
| COM-CLI-04 Registrar interação | X | | X (novo) | | S |
| COM-CLI-05 Duplicados e mesclagem | X | | | Tela de Duplicados e janela | S |
| COM-ATI-01 Criar atividade | X | X | X | Horário padrão | S |
| COM-ATI-02 Lista e reagendar | X | X | X | | S |
| COM-ATI-03 Calendário | | X | X | Arrastar | S |
| COM-ATI-04 Tipos de atividade | X | | X | | S |
| COM-ATI-05 Adicionar à agenda | X | | | Abrir o arquivo no calendário | S |
| **COM-BRI-01 Briefing e recortes** | X | | | Visual; propostas vencendo | **N** |
| **COM-BRI-02 Radar: concluir e reagendar** | X | X | X (novo) | Reagendar na tela | **N** |
| **COM-MET-01 Criar e excluir meta** | X | | X (novo) | | **N** |
| **COM-MET-02 Cinco métricas fixas** | X | | | | **N** |
| COM-MET-03 Personalizada e prévia | X | X | | Painel da prévia | S |
| **COM-MET-04 Validações e permissões** | X | | | Mensagens na tela | **N** |
| COM-REL-01 Painel e gráfico | X | | X | Modo Apresentar | S |
| COM-REL-02 Privado e compartilhado | X | | X | | S |
| **COM-REL-03 Dados respeitam o escopo** | X | | | | **N** |

Resumo: 35 cenários. Antes desta rodada, 28 tinham cobertura automatizada razoável e 7 não. Agora os 35 têm, e 20
deles ainda têm uma parte só de tela que fica no roteiro manual.

## 6. Lacunas e testes adicionados

### Testes que não existiam e foram escritos

| Camada | Arquivo | Testes | O que prova |
|---|---|---|---|
| INT | `tests/AST.Comercial.Tests/Integracao/AceiteMetasTests.cs` | 9 | Negócios ganhos (empresa, equipe, usuário e ranking), negócios criados, atividades concluídas, propostas aprovadas, validações, cor, editar e excluir, permissões do vendedor, realizado conforme o que cada um vê |
| INT | `.../AceiteRelatoriosTests.cs` | 6 | Painel privado e compartilhado, regras de nome e gráfico, ordem, exclusão lógica, dados por escopo |
| INT | `.../AceiteBriefingIndicadoresTests.cs` | 8 | Briefing (contagens, radar, recortes, visibilidade, concluir, login) e indicadores do negócio (dias na etapa, prazo, próxima atividade, limite de 500) |
| INT | `.../AceiteNegociosTests.cs` | 5 | Novo negócio com responsável e previsão, troca de responsável, negócio fechado não anda, checklist obrigatório e pendências do ganho, reagendar e concluir várias |
| VIT | `AST.Comercial.Web/src/composables/__tests__/aceiteComercial.spec.ts` | 12 | Filtro "Com novidades", recorte do quadro, visão Dia do calendário e título do dia, valor do resumo do cliente |
| E2E | `AST.Comercial.Web/e2e/aceite-comercial.e2e.ts` | 3 | COM-MET-01, COM-BRI-02 e COM-CLI-04 |

Total: 28 testes de integração, 12 de vitest e 3 e2e novos. Nenhum código de produção foi alterado e nenhum bug foi
encontrado pelos testes novos.

### O que continua manual, e por quê

- **Arrastar** card no quadro e atividade no calendário: o arrastar do navegador não é confiável no Playwright e as
  regras por trás (mover etapa e reagendar) estão cobertas pelos testes de integração.
- **Troca Kanban/Tabela, "Todos os funis", ponto de "não lido", etiquetas no painel lateral, bloco de status,
  aparência do funil, janela do item de produto, atalho "Configurar automações":** só aparência e navegação; as
  regras estão em integração. Foi usado o limite de 3 e2e novos desta rodada nos fluxos de maior valor.
- **Tela de Duplicados e janela "Mesclar"** (COM-CLI-05): sem e2e. Recomendo ser o próximo e2e (varredura,
  **Mesclar**, conferir os vínculos).
- **Consulta real de CNPJ** (COM-CLI-01): depende da BrasilAPI.
- **Horário padrão da atividade** (próxima hora cheia): a regra mora dentro do formulário e não tem teste de unidade.
  Mover `vencimentoPadrao` para um módulo puro permitiria testar; não foi feito para não mexer em código de produção.
- **Propostas vencendo no briefing:** o servidor monta a frase e o radar, mas nenhum teste cria proposta vencendo.
- **Modo Apresentar** dos relatórios e **reagendar pelo radar**: só tela.
- Os 3 e2e novos **não foram executados** nesta rodada (regra do ambiente). Os seletores foram conferidos no código
  dos componentes e o arquivo passa no `vue-tsc`.

## 7. Pendências e riscos conhecidos da área

- **Metas e relatórios mostram números diferentes para pessoas diferentes** (decisão do cliente). O perfil
  Vendedor vê as metas da empresa e das equipes (a lista não é filtrada), mas o realizado é calculado sobre os
  negócios, atividades e propostas que **quem consulta** enxerga. Uma meta da empresa pode mostrar 3 ganhos para o
  admin e 1 para o vendedor, e o ranking mostra só quem ele enxerga. O teste
  `Realizado_da_meta_da_empresa_depende_do_que_quem_consulta_enxerga` registra isso; se a decisão for mostrar o total
  da empresa a todos, o cálculo precisa ignorar o escopo de visibilidade.
- No filtro **Equipe** das metas aparecem as metas de todas as equipes, não só as da equipe do usuário.
- **Briefing:** "Em risco" e as sugestões de clientes usam os 300 negócios abertos de maior valor do recorte; "Propostas
  vencendo" só conta proposta ligada a um negócio, aguardando resposta, na última revisão, nos próximos 7 dias. O
  radar mostra no máximo 5 itens de cada tipo e 12 no total (as atrasadas mais antigas primeiro).
- **Indicadores** aceitam até 500 negócios por consulta. O filtro **Com novidades** usa no máximo os 400 ids mais
  recentes (limite da URL); acima disso, parte dos negócios não lidos fica fora do filtro.
- A API aceita mais de um vínculo por atividade (cliente e negócio juntos); só o formulário limita a um.
- Soma por coluna do quadro vale só para os cartões carregados (a coluna avisa "parcial").
- A lista de ícones do funil existe no servidor e no front e precisa ficar igual (`docs/resumo-fases.md`).
- Importação de planilha ainda não respeita o remanejamento do funil; a automação "Mover etapa" respeita.
- Mesclar dispara o gatilho "Removido" no registro que sai; a varredura de duplicados só existe em Configurações.
- **Bug antigo de auditoria** (`docs/resumo-fases.md`): alterar o cadastro de um campo grava o histórico com o id do
  campo na entidade do campo, e o Histórico de um cliente com o mesmo id mostra a alteração. Afeta a leitura do
  Histórico do cliente e precisa de decisão do dono.
- Exclusão de meta, painel e gráfico é lógica (os dados ficam no banco, inativos).
- Consulta de CNPJ: sem acesso à BrasilAPI o cadastro segue manual; o timeout é curto.
- Divergências entre documentação e código: nenhuma que mude o comportamento descrito em `docs/`. Dois pontos que a
  documentação não deixa claros e que estão descritos aqui: o cálculo das metas conforme o escopo de quem consulta e o
  fato de o Resumo só aparecer com o módulo Ast ligado, embora o briefing não use IA.
