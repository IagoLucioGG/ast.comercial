# Revisão de UX: demais telas

Mesma abordagem da revisão de propostas (`docs/revisao-ux-propostas.md`). As capturas são do ambiente de
desenvolvimento, com os dados de demonstração, em desktop 1440×900 e celular 390×844, como administrador e como
vendedor (Carlos). Estão em `docs/revisao-ux-geral/`. Cada item traz o problema, por que importa, a sugestão e o esforço
(P = horas, M = até 1 dia, G = mais de 1 dia).

## Situação
Lote 1 feito (commit d1eb08d): A1 a A6, M1, M2, M3 e M8, mais B1 e B2. As capturas 01 a 07, 13 e 21 a 26 foram refeitas
depois das mudanças; as demais são da revisão original.
- **A1**: os números de "agora" (negócios abertos, atividades, propostas vencendo, em risco) ficam só no briefing. Abaixo,
  **Resultados do período** (ganhos, conversão, propostas aguardando aprovação) segue o mesmo recorte Meus/Minha
  equipe/Todos e diz qual é. O Radar do dia tem **Concluir** e **Reagendar** (amanhã ou próxima semana) em cada atividade
  (o briefing passou a mandar o id da atividade). No celular os cartões ficam em duas colunas.
- **A2**: no celular (até 640 px) as listas viram cartões (título e três informações), o **Novo** flutua no canto e os
  filtros salvos ficam recolhidos em "Filtros salvos". Vale para todas as telas da TabelaEntidade.
- **A3**: Clientes com Nome, Responsável, Negócios abertos, Valor em aberto, Última atividade e Cidade/UF; CNPJ, e-mail,
  telefone, status, origem, situação e data de criação ficam em Colunas. Os números vêm de um endpoint novo,
  `GET odata/Clientes@Resumo?ids=` (até 100 por vez, com os filtros de empresa e visibilidade). O valor soma os negócios
  sem converter moeda. O `$expand` da lista passou a pedir só os campos usados (`Responsavel($select=Nome)`).
- **A4**: cabeçalho do cliente com **Novo negócio** (já com o cliente escolhido), **Nova atividade** (já vinculada),
  **Ligar** e **E-mail**, e o resumo (responsável, negócios abertos e valor, última e próxima atividade). A aba Dados
  esconde os campos vazios, com "Mostrar campos vazios (N)"; obrigatórios vazios continuam à vista.
- **A5**: o cartão do menu diz "Sua meta do mês", "Meta da equipe" ou "Meta da empresa" e nunca mostra a meta pessoal
  de outra pessoa; o título abre Metas no filtro da meta. Metas sem meta própria no período passa sozinha para as da
  equipe ou da empresa, com aviso. No vazio ficou só um botão (B1).
- **A6**: Hoje antes de Atrasadas; atrasadas mostram 5 com "Ver todas as N"; **Reagendar** em cada linha (amanhã,
  próxima semana, escolher data); **Selecionar** para concluir ou adiar várias. No celular o título aparece inteiro.
- **M1**: os vendedores viraram um seletor "Responsável" com a quantidade; a frase do gestor virou dica no seletor de
  funil; o selo "12d" explica "12 dias sem movimentação"; a coluna é "Ganhos no mês"; no toque a dica fala do menu ⋮.
- **M2**: cabeçalho do negócio com **Nova atividade** e **Nova proposta**, a próxima atividade (ou o aviso de que não há)
  e os dias sem movimentação; a aba Dados não repete título, valor e previsão e esconde os vazios; no celular a barra
  de etapas vira "Etapa 2 de 3: Proposta enviada". Dias **na etapa** não existem no sistema; ficou "sem movimentação".
- **M3**: botão final "Criar" ao criar e "Salvar" ao editar (cliente, contato, negócio, atividade); "Criar e abrir"
  continua quando a tela abre o registro (produto, proposta). Títulos "Novo cliente"/"Novo contato"; rótulos sem caixa
  alta no contato; o placeholder não repete o rótulo. A atividade continua numa gaveta (o formulário é maior).
- **M8**: título nas listas (Clientes, Contatos, Pedidos, Propostas); vazio com o texto da tela, o botão de criar e
  "Importar planilha" para o administrador; vazio por busca ou filtro com **Limpar filtros**; "Filtros salvos" no painel.
- **B2**: "2 atrasadas" em vez de "2 atrasada(s)"; também no ganhos/perdidos.

Lote 2 feito (commit 2486cf2): M4, M5, M6, M7, M9, M10, B3, B4 e B5; B6 investigado. Com isso, todos os itens desta
revisão estão tratados. As capturas 14 a 20 e 28 foram refeitas; `19b-calendario-dia.png` é nova.
- **M4**: novo negócio com Responsável (padrão: quem cria) e Previsão de fechamento; a previsão segue a exigência do
  formulário rápido do funil.
- **M5**: nova atividade com vencimento hoje na próxima hora cheia (depois das 23h, amanhã 9h), Responsável e uma busca
  única de vínculo (negócios, clientes e contatos ao mesmo tempo).
- **M6**: no Novo cliente, ao sair do CNPJ válido a tela busca os dados públicos e preenche só os campos vazios (razão
  social, nome, e-mail, telefone, CEP, endereço, cidade, UF), com a situação cadastral. Endpoint `GET api/cnpj/{cnpj}`
  (valida os dígitos antes; consulta a BrasilAPI com host fixo e 8 s de tempo; exige ver Cliente). Responsável não entrou:
  o formulário vem do banco e o servidor já põe quem cria.
- **M7**: rótulos sem o prefixo do funil quando há um só, texto inteiro na dica, títulos em duas linhas, "R$" nos campos
  de valor, linha com menos de 3 pontos desenhada como barras, ações num menu ⋯ (Ampliar continua à vista).
- **M9**: sem o Ast ligado, a barra do topo diz "Ast não configurado" (admin: botão Configurar; vendedor: dica) e a
  pergunta não é enviada; a gaveta mostra só o aviso.
- **M10**: dica com hora, vínculo e título; "+N mais" abre o dia; visão **Dia** (agenda com "Sem horário"); atrasadas
  com fundo próprio; arrastar para outro dia reagenda mantendo a hora.
- **B3**: "Automações em execução" (fila de processamento) e "Registro de alterações" (registros), com a descrição.
- **B4**: Novo produto com máscara de moeda em Preço base e Custo e Unidade em lista (com "Outra…").
- **B5**: Aprovações atualiza ao voltar para a aba e a cada 60 s (sem notificações no front, não há evento para ouvir).
- **B6**: no banco de desenvolvimento não há automações; as 8 atividades "Retornar contato (1)/(2)" foram criadas em 2
  segundos no dia 07/12, por um script de dados de demonstração. Não é comportamento do sistema.

Pendências do lote 2 feitas (commit a757f28):
- **B4**: a edição do produto (aba Dados) também tem máscara de moeda em Preço base e Custo e Unidade em lista; a lista
  de unidades fica num lugar só (`tiposProduto.ts`).
- **B6**: a ação "Criar tarefa" ganhou a opção **Não cria se já houver tarefa aberta com o mesmo título no registro**
  (`naoRepetir`). Com ela marcada, a execução registra "ignorada (já existe tarefa aberta igual)" em vez de duplicar.
- **M6**: testes do `GET api/cnpj/{cnpj}` com consulta falsa: 200 com os dados, 404 quando o CNPJ não existe e 502
  quando o serviço público cai (os testes não acessam a internet).

Não entraram: detalhe de pedido e de produto (a base de demonstração não tem pedidos nem produtos) e as telas de
Configurações por dentro (cadastros do admin), que seguem o mesmo padrão de lista.

## Resumo

| Prioridade | Quantidade | O que são |
|---|---|---|
| Alta | 6 | Números que se contradizem, telas que não funcionam no celular, telas de uso diário sem o essencial |
| Média | 10 | Atrito no uso diário e falta de padrão entre telas |
| Baixa | 7 | Acabamento |

Sugestão de primeiro lote: todos os de prioridade alta e os médios M1, M2, M3 e M8 (funil, negócio, modais de criação e
listas). São as telas que o vendedor abre o dia inteiro.

## Prioridade alta

**A1. Resumo: dois blocos de números com escopos diferentes, e no celular a página tem quase 3.000 px.**
(`01-resumo.png`, `21-celular-resumo.png`, `26-vendedor-resumo.png`)
Os cartões do topo seguem o seletor Meus/Minha equipe/Todos ("Negócios abertos: 1"), mas o bloco Indicadores logo abaixo
mostra a empresa ("Negócios em aberto: 16") sem dizer isso. Atividades aparecem duas vezes ("0 hoje · 2 atrasadas"). Para
o vendedor os dois blocos repetem os mesmos números. O Radar do dia lista atividades vencidas sem nenhuma ação.
Sugestão: um só bloco de indicadores, obedecendo ao seletor (e dizendo o escopo); no Radar, Concluir e Reagendar em cada
item; no celular, cartões em duas colunas e as listas com "ver mais". Esforço M.

**A2. Listas no celular: tabela de 9 a 10 colunas e o botão Novo fora da tela.** (`24-celular-clientes.png`)
Clientes, Contatos, Pedidos e Produtos usam a mesma tabela larga; no celular aparecem três colunas e o resto rola de
lado. O botão **Novo** fica cortado na borda direita, e o painel "Todos +" ocupa o topo.
Sugestão: no celular, cada registro como cartão (nome e duas informações), Novo como botão flutuante e o painel de
filtros salvos recolhido. Vale para todas as telas que usam a TabelaEntidade. Esforço M.

**A3. Lista de clientes com colunas vazias e sem o que o vendedor procura.** (`04-clientes.png`)
Das 10 colunas padrão, 7 aparecem com "-" (Documento, E-mail, Telefone, Cidade, UF, Status, Origem). "Status" e
"Situação" ficam lado a lado e confundem. Faltam responsável, negócios abertos (quantidade e valor) e última atividade.
O círculo com a inicial não acrescenta nada.
Sugestão: colunas padrão Nome, Responsável, Negócios abertos, Valor em aberto, Última atividade, Cidade/UF; o resto
fica em Colunas. Esforço M.

**A4. Detalhe do cliente sem resumo nem ações.** (`05-cliente-detalhe.png`)
O cabeçalho tem só o nome e os colaboradores. Não mostra responsável, negócios abertos, valor, última interação, nem
telefone e e-mail. Não há ação rápida (Novo negócio, Nova atividade, Ligar, E-mail). A aba Dados lista 11 campos, 10 deles
"-". "Responsável: -" convive com "Ninguém além do responsável".
Sugestão: cabeçalho com responsável, contato principal (com ligar/e-mail), negócios abertos e valor, próxima
atividade, e as ações Novo negócio e Nova atividade; na aba Dados, esconder campos vazios atrás de "Mostrar campos
vazios". Esforço M.

**A5. "Meta do mês" no menu não diz de quem é, e a tela Metas diz que não há meta.** (`26-vendedor-resumo.png`,
`13-metas.png`)
O vendedor vê "R$ 41.400 de R$ 350 mil"; sem meta própria, o cartão usa a primeira meta de valor que encontrar. Ao
abrir Metas, o filtro padrão "Minhas" mostra "Nenhuma meta neste período". Quem olha não sabe se a meta é dele, da equipe
ou da empresa.
Sugestão: título "Sua meta", "Meta da equipe" ou "Meta da empresa" conforme a meta mostrada; o clique abre Metas no
filtro dessa meta; Metas abre no filtro que tem meta no período. Esforço P.

**A6. Atividades atrasadas sem ação rápida, e no celular o título some.** (`07-atividades.png`, `25-celular-atividades.png`)
Com 19 atrasadas, Hoje e Próximas ficam no fim da página. Para cada uma só há o círculo de concluir; reagendar exige
abrir. Não há seleção de várias. No celular o título vira "Retornar c..." porque a etiqueta do vínculo ocupa a linha, e
a aba Calendário aparece cortada.
Sugestão: Hoje primeiro e Atrasadas recolhível com o total; em cada linha, Reagendar (amanhã, próxima semana, data) e
seleção múltipla para concluir ou reagendar; no celular, vínculo e responsável abaixo do título. Esforço M.

## Prioridade média

**M1. Funil: barra de filtros em duas linhas e informações sem explicação.** (`02-negocios-funil.png`, `22-celular-negocios.png`)
Escopo (Meus/Minha equipe/Todos), "Toda a visão" e um botão por vendedor quebram em duas linhas. O botão "Criar" fica
sozinho abaixo do título (no topo já existe "Novo negócio"). A frase "Etapas e regras deste funil são configuradas pelo
gestor" ocupa a barra. O selo "12d" (dias parado) não tem explicação, e fica vermelho ou cinza sem legenda. Com o filtro
"Abertos", a coluna Ganhos continua aparecendo. No celular o texto pede para arrastar os cards, mas no toque o caminho é
o menu ⋮.
Sugestão: vendedores num seletor com busca ("Responsáveis: 5"); "Novo negócio" na barra; dica no selo ("12 dias sem
movimentação"); coluna Ganhos só com "Abertos e ganhos"; texto de ajuda conforme o dispositivo. Esforço M.

**M2. Detalhe do negócio: cabeçalho repete a aba Dados e falta o próximo passo.** (`03-negocio-detalhe.png`,
`23-celular-negocio-detalhe.png`)
Cliente, valor e previsão aparecem no cabeçalho e de novo em Dados, que mostra "Moeda -", "Contato principal -",
"Fechado em -". Não aparece a próxima atividade nem há atalho para Nova atividade ou Nova proposta. A barra de etapas
não diz há quantos dias o negócio está na etapa. No celular, a barra de etapas e as abas ficam cortadas.
Sugestão: próxima atividade e ações Nova atividade / Nova proposta no cabeçalho; dias na etapa atual; Dados sem os
campos já mostrados e sem os vazios; no celular, etapas como "2 de 3 · Proposta enviada" com seletor. Esforço M.

**M3. Modais de criação sem padrão.** (`16-negocio-novo.png`, `17-cliente-novo.png`, `18-atividade-nova.png`,
`27-contato-novo.png`, `28-produto-novo.png`)
O botão final é "Criar negócio", "Salvar", "Criar", "Salvar" e "Criar e abrir". Só o contato usa rótulos em maiúsculas.
Títulos "Novo Cliente" e "Novo contato". A atividade abre numa gaveta e os outros num modal. O cliente repete o rótulo
como placeholder ("Nome" dentro do campo Nome).
Sugestão: um padrão (modal; título "Novo cliente"; botão "Criar" ou "Criar e abrir" quando abre o registro; rótulos
como nas telas de propostas). Esforço P.

**M4. Novo negócio sem responsável e sem previsão.** (`16-negocio-novo.png`)
Pede título, cliente, valor, moeda e etapa. Responsável (gestor criando para o vendedor), previsão de fechamento e
contato ficam para depois, e a previsão é o que alimenta os relatórios de previsão.
Sugestão: responsável (padrão: quem cria), previsão de fechamento e contato do cliente escolhido. Esforço P.

**M5. Nova atividade: sem data padrão, sem responsável e vínculo numa lista simples.** (`18-atividade-nova.png`)
O vencimento começa vazio, não há responsável (o gestor não consegue passar uma tarefa) e o vínculo pede dois passos:
escolher o tipo (cliente, contato, negócio) e depois buscar.
Sugestão: vencimento hoje na próxima hora cheia; responsável; uma busca única de vínculo que procura em negócios,
clientes e contatos. Esforço M.

**M6. Novo cliente sem busca de CNPJ e sem responsável.** (`17-cliente-novo.png`)
A Ploomes preenche razão social e endereço a partir do CNPJ. Aqui tudo é digitado. Também não há responsável.
Sugestão: ao sair do CNPJ, buscar os dados públicos (BrasilAPI, com o aviso de duplicidade que já existe) e preencher;
campo responsável. Esforço M.

**M7. Relatórios: rótulos cortados, valores sem moeda e ícones demais.** (`14-relatorios.png`)
"Funil Padrão B2B › Pro..." aparece duas vezes (Prospecção e Proposta enviada), o título "Conversão: negócios p..." é
cortado, "473.800,00" não tem "R$", "Valor ganho por mês" é uma linha com um ponto só, e cada gráfico mostra 5 ícones
(ampliar, mover, mover, editar, excluir) o tempo todo.
Sugestão: sem o nome do funil quando há um só; dica com o texto inteiro; moeda nos valores; barras quando há poucos
meses; ações num menu ⋯ que aparece ao passar o mouse. Esforço M.

**M8. Listas: estado vazio sem ação e sem título de página.** (`06-contatos.png`, `08-pedidos.png`, `10-produtos.png`)
"Nenhum registro encontrado" sem dizer o que fazer. Clientes, Contatos e Pedidos não têm título (Atividades, Metas e
Aprovações têm). O painel "Todos +" (filtros salvos) não tem rótulo e ocupa 200 px.
Sugestão: título da tela; vazio com "Nenhum contato ainda" e os botões Novo e Importar (e "Limpar filtros" quando o
vazio vem da busca); painel com o título "Filtros salvos". Esforço P.

**M9. Ast sem configuração: a pergunta é aceita e o erro aparece duas vezes.** (`20-busca-ast.png`)
A barra do topo aceita a pergunta; a gaveta mostra o aviso amarelo "não está ligado" e, logo abaixo, a mesma coisa em
vermelho. O vendedor não tem o que fazer com "um administrador pode configurar".
Sugestão: sem o Ast configurado, a barra mostra "Ast não configurado" (admin: leva à configuração; vendedor: some);
na gaveta, só o aviso. Esforço P.

**M10. Calendário: títulos cortados e sem visão de dia.** (`19-calendario.png`)
"15:00 Retornar co..." em todas as entradas, "+7 mais" sem prévia, só Mês e Semana. As atrasadas só se distinguem pela
hora em vermelho.
Sugestão: dica com o título inteiro; visão Dia (agenda); atrasadas com fundo próprio; arrastar para reagendar. Esforço M.

## Prioridade baixa

- **B1.** Metas vazias mostram "Nova meta" e "Criar meta" ao mesmo tempo (`13-metas.png`). Deixar um. Esforço P.
- **B2.** "2 atrasada(s)" no Resumo: usar singular e plural. Esforço P.
- **B3.** Configurações: "Fila de processamento" e "Registros" são nomes técnicos; acrescentar a descrição (como já há
  na busca) ou renomear ("Automações em execução", "Registro de alterações"). Esforço P.
- **B4.** Novo produto: Preço base e Custo sem máscara de moeda (o CampoMoeda já existe); Unidade como lista (un, h,
  mês, licença). Esforço P.
- **B5.** Aprovações: botão Atualizar manual; atualizar ao voltar para a aba e quando chegar notificação. Esforço P.
- **B6.** Atividades "Retornar contato (1)" e "(2)" repetidas para o mesmo negócio (dados de demonstração): conferir de
  onde vem o sufixo e se a automação está criando atividades duplicadas. Esforço P.
- **B7.** A faixa branca abaixo do menu lateral nas capturas de página inteira é da captura, não da tela (como o A5 de
  propostas).

## O que já está bom
- Configurações em grupos, com busca (`15-configuracoes.png`).
- Funil com valor por etapa, probabilidade, etiquetas e "Vence em 4d" no card (`02-negocios-funil.png`).
- Resumo com perguntas prontas para o Ast e o Radar do dia (`01-resumo.png`).
- Aprovações com Pendentes para mim, Solicitadas por mim e Histórico (`12-aprovacoes.png`).
- Nova atividade com o tipo em botões e exemplo no título (`18-atividade-nova.png`).
- Celular do funil: colunas empilhadas com menu ⋮ em cada card (`22-celular-negocios.png`).
