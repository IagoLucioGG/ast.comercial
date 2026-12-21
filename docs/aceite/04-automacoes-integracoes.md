# Aceite 04: Automações, etiquetas, integrações e importação

Área: **Automações e integrações** do AST Comercial. Prefixo dos cenários: **AUT**.
Escrito em 21/12/2026, sobre o commit `d7f573f` (mais as correções e os testes desta etapa, descritos na seção 6).
Leitor: gestor comercial do cliente (seções 1, 2 e 4) e time técnico (seções 3, 5, 6 e 7).

---

## 1. Visão geral

Esta área reúne o que faz o CRM trabalhar sozinho e conversar com o resto da empresa:

- **Automações**: regras "quando acontecer X, se Y, então faça Z", configuradas em Configurações > Automações. Cada execução fica na fila ("Automações em execução") e no histórico da automação.
- **Etiquetas e tipos de interação**: cadastros usados pelas automações (ações "Adicionar etiqueta" e "Registrar no histórico") e pelas telas.
- **Integrações**: RD Station (entrada de leads), chaves de API (`X-Api-Key`), REST hooks para Zapier, Make e n8n, usuários de integração, agenda `.ics` (Google Agenda e Outlook) e webhook de entrada das "Integrações e aplicativos".
- **Importação de dados** por planilha CSV (clientes, contatos, produtos e negócios), importação de campos da Ploomes e consulta de CNPJ (BrasilAPI) no cadastro de cliente.

As regras valem no **servidor**: a tela só ajuda a configurar. Toda ação de automação passa pelas mesmas regras das telas (funil, checklist, motivo de perda, permissões do funil).

---

## 2. O que foi entregue

Menu: **Configurações** (ícone de engrenagem no menu lateral). Os caminhos abaixo partem dali. Quem não é administrador não vê Automações, Integrações nem Importação, a menos que o perfil tenha a permissão correspondente na matriz do perfil.

### 2.1 Automações (paridade 5.1 a 5.4)

**Onde:** Configurações > Geral > **Automações**. Lista por entidade (Cliente, Pessoa de contato, Negócio, Atividade, Proposta, Funil), busca por nome, interruptor de ativa/inativa, botões de histórico, editar e excluir.

**Quem pode usar:** Administrador. Perfis personalizados podem receber a entidade "Automação" na matriz de permissões. O Vendedor padrão não tem; a rota responde 403 e a tela nem abre.

**Editor** (painel lateral "Regras da automação"), em quatro passos:

1. **Descrição**: nome (obrigatório, até 200), descrição (até 1.000).
2. **Gatilho**: "Quando executar", mais "Impedir disparo por outras automações" e "Automação ativa".
3. **Filtro** (opcional): blocos de condições. Dentro do bloco as condições valem juntas (**E**); entre blocos basta um ser verdadeiro (**OU**). Botões: "Adicionar condição", "Adicionar bloco (OU)", duplicar e remover bloco. Até 50 condições. Sem condição, a automação sempre executa.
4. **Ações**: executadas de cima para baixo, com mover para cima/baixo e remover. Até 20 ações.

Cancelar, Esc e X com alterações pedem confirmação ("Descartar as alterações não salvas?"). Salvar valida tudo e lista o que falta ("Corrija antes de salvar").

**Gatilhos implementados** (o campo "Quando executar" só mostra os da entidade escolhida):

| Gatilho | Entidades | Quando dispara |
|---|---|---|
| Criado | Cliente, Contato, Negócio, Atividade, Funil | Ao criar o registro |
| Editado | as mesmas | Ao salvar uma edição |
| Removido | as mesmas | Ao excluir |
| Concluído | Atividade | Ao concluir |
| Status mudou | Negócio, Proposta | Ganhou, perdeu ou reabriu; na proposta, ao rejeitar |
| Etapa mudou | Negócio | Ao mudar de etapa. Filtre pela etapa de destino com o campo `EtapaId` |
| Vencido | Negócio | Negócio aberto passou do prazo da etapa. Sai uma vez por entrada na etapa |
| Etiqueta adicionada / removida | Cliente, Contato, Negócio, Proposta, Atividade | Ao aplicar ou retirar etiqueta (tela, automação ou importação). Filtre pela etiqueta com o campo `EtiquetaId` |
| Proposta criada | Proposta | Ao criar |
| Proposta enviada | Proposta | Na primeira vez que a proposta é compartilhada |
| Proposta visualizada | Proposta | Quando o cliente abre o link pela primeira vez |
| Proposta aprovada | Proposta | Aprovação interna ou aceite pelo link público |
| Proposta vencendo | Proposta | 3 dias antes da validade, se o cliente não respondeu |
| Proposta expirada | Proposta | A validade terminou sem resposta |
| Periodicamente | todas | Uma vez por dia, no horário informado, **no fuso da conta** (Configurações > Dados da empresa). Sem registro associado |

"Campo alterado" aparece no catálogo como "em breve" e **não dispara** (paridade 5.1 fica parcial).

**Operadores do filtro:** Igual a, Diferente de, Contém, Não contém, Maior que, Menor que, Maior ou igual a, Menor ou igual a, Está vazio, Não está vazio, Começa com, Termina com e **Fórmula (verdadeiro ou falso)**. A condição por fórmula usa a mesma linguagem das fórmulas de campo; fórmula com erro, sintaxe inválida ou que passa do tempo conta como **falsa** e a mensagem aparece no histórico. "Mudou para" e "Mudou de" aparecem como "em breve" e nunca são satisfeitos.

**Ações implementadas:**

| Ação | Vale para | O que faz | Regras do servidor |
|---|---|---|---|
| Editar dados | Cliente, Contato, Negócio, Atividade, Proposta | Grava campos do sistema ou personalizados | Negócio passa pelas regras do funil. Não grava Id, empresa, datas, status, motivo de perda, aprovação. Campo calculado por fórmula é recusado |
| Criar tarefa | todas | Cria atividade com título, descrição, tipo, responsável e prazo em dias (0 a 3.650; padrão 3) | Herda cliente, negócio e responsável do registro. "Não repetir": não cria se já houver tarefa aberta igual no registro |
| Concluir tarefa | Atividade, Negócio, Cliente | Conclui as tarefas abertas (opcional: só de um tipo) | |
| Mover etapa | Negócio | Muda a etapa | Respeita checklist obrigatório e regras do funil |
| Alterar status | Negócio | Ganha, perde ou reabre | Passa pelas opções do funil (pode ganhar/perder) e por status por funil |
| Ganhar negócio | Negócio | Marca como ganho | Mesmas validações de ganhar (itens, contato, dados do cliente, última etapa) |
| Perder negócio | Negócio | Marca como perdido, com motivo | Motivo obrigatório se o funil exigir |
| Adicionar colaborador | Negócio, Cliente | Inclui usuário como colaborador | Usuário precisa existir e estar ativo |
| Alterar responsável | Negócio, Cliente, Atividade, Proposta | Troca o responsável | idem |
| Adicionar / Remover etiqueta | todas | Aplica ou retira etiqueta | Recusa etiqueta fora do "Vale para" |
| Registrar no histórico | todas | Cria registro de interação com o tipo escolhido (vazio = tipo padrão) | Tipo de outra empresa é recusado |
| Chamar webhook | todas | Chama uma URL (POST, GET, PUT, PATCH, DELETE), com cabeçalhos e corpo | Só http/https públicos; bloqueia localhost, `.local`, `.internal`, IPs privados e usuário/senha na URL, no cadastro **e de novo na conexão** (anti-SSRF) |
| Enviar e-mail | todas | Envia para responsável, cliente, contato, usuário fixo ou e-mails digitados (até 10), com cópia | Assunto (200) e mensagem (5.000) aceitam variáveis como `$cliente.Nome`; valores entram como texto (sem HTML injetado). O e-mail sai **depois** de gravar tudo, e uma nova tentativa nunca reenvia |

Ações "Notificar usuário", "Criar contato", "Criar proposta", "Criar negócio" e "Gerar documento" aparecem como "em breve" e são recusadas ao salvar.

**Gatilho "Periodicamente":** só aceita as ações Criar tarefa, Registrar no histórico, Chamar webhook e Enviar e-mail (este só para usuário fixo ou e-mails digitados). Intervalo personalizado e data de início não existem: é uma vez por dia no horário.

**Regras gerais de execução:**

- **Tudo ou nada:** se uma ação falha, as anteriores da mesma execução são desfeitas. O e-mail só sai depois do commit.
- **Recusa de regra** (checklist, motivo de perda, permissão): vira "Falha" com a mensagem "Recusada pela regra: ..." e **não repete**.
- **Outras falhas** repetem até 3 vezes, com espera de 10 s, 40 s e 90 s; depois ficam "Falha definitiva".
- **Impedir disparo por outras automações:** a automação ignora eventos gerados por outra automação.
- **Cascata:** uma automação nunca dispara a si mesma, e a cadeia para no quarto elo (profundidade máxima 3).
- Nome do autor nos históricos: "Automação (quem disparou)", ou o **usuário de automação** da empresa quando o funil tem essa opção ligada.
- Excluir ou desativar a automação cancela os itens pendentes dela na fila.

### 2.2 Automações em execução e histórico (paridade 5.1)

- **Configurações > Geral > Automações em execução:** a fila de processamento. Filtro por status (Pendente, Em execução, Concluído, Falha, Falha definitiva, Cancelado), colunas Automação, Gatilho, Registro, Status, Tentativas, Próxima tentativa e Criado, atualização automática a cada 10 s (botões "Pausar atualização" e "Atualizar agora"), 25 itens por página.
- **Histórico de execuções:** na lista de automações, botão de histórico (ícone de relógio) de cada linha abre o painel "Histórico: nome". Filtro por status (Sucesso, Falha, Filtro não atendido, Em execução, Cancelada), duração, registro, quem disparou e, ao expandir, o erro e os detalhes de cada ação.

### 2.3 Etiquetas e tipos de interação (paridade 7.3 e 7.4)

- **Configurações > Opções pré-cadastradas > Etiquetas:** nome, cor (`#RRGGBB`), **descrição** (até 300) e **"Vale para"** (Cliente, Contato, Negócio, Proposta, Atividade; nenhuma marcada = vale para todas). O servidor recusa aplicar a etiqueta em entidade fora do "Vale para", pela tela e pela automação. Criar, editar e excluir exigem a permissão geral "Configurar marcadores"; aplicar etiqueta num registro não exige.
- **Configurações > Opções pré-cadastradas > Tipos de interação:** cadastro com nome, ícone, cor, ordem e padrão. A empresa nasce com os tipos iniciais, com "Nota" como padrão. O tipo aparece na linha do tempo do registro e no filtro. Excluir um tipo move os registros para outro; o padrão não se exclui.

### 2.4 Integrações (paridade 11.1, 11.3, 11.4 e 11.5)

Todas em **Configurações > Integrações**, só para o Administrador.

- **Integrações prontas** (três abas):
  - **RD Station:** "Nova conexão" com funil, etapa, responsável (fixo ou rodízio), etiqueta do negócio, "Cliente ou contato que já existe" (reaproveitar ou criar novo) e mapeamento de campos (padrão: nome, e-mail, telefone, cargo, empresa, cidade, estado e site). O sistema gera uma **URL secreta** (`/api/publico/rd-station/{token}`) que o RD cadastra como webhook de conversão. Cada lead vira cliente, contato e negócio; o mesmo lead e a mesma conversão não se repetem (idempotência); duplicado por e-mail ou CNPJ reaproveita o cliente e cria só o negócio. Token errado ou conexão desligada responde 404; formato inválido, 422; até 50 leads por envio e 256 KB; limite de 120 envios por minuto por IP e 3.000 por hora por conexão. "Gerar nova URL" invalida a antiga.
  - **Chaves de API:** "Nova chave" ligada a um usuário de integração. A chave (`astk_...`) aparece **uma vez**; o servidor guarda só o hash. Vale as permissões do usuário de integração (perfil de acesso dele) e vai no cabeçalho `X-Api-Key`. "Revogar" derruba também os hooks assinados com ela. Chaves são isoladas por empresa.
  - **Zapier, Make e n8n:** lista as assinaturas de REST hooks (evento, destino, última entrega, falhas) com "Ver entregas" e "Cancelar assinatura". Quem assina é o Zapier/Make/n8n, pela API: `POST /api/hooks` com `{ entidade, evento, url }` e a chave no cabeçalho. 19 eventos (criado, editado, removido, etapa mudou, status mudou, concluído, proposta criada/enviada/aprovada, entre outros). Cada envio leva `X-AST-Signature` (HMAC-SHA256 de "carimbo.corpo"), `X-AST-Event`, `X-AST-Delivery` e `X-AST-Timestamp`. Falhas repetem até 6 vezes (1 min, 5 min, 30 min, 2 h, 6 h). HTTP 410 do destino cancela a assinatura. URL interna ou com usuário/senha é recusada. Só vale para quem vê a entidade com escopo "Todos".
- **Usuários de integração:** "Novo usuário de integração" (nome, e-mail como identificador, descrição, perfil de acesso das chaves, e a opção "Ao criar cliente ou contato, usar o existente com o mesmo CNPJ/CPF ou e-mail"). O **token** do usuário aparece uma vez (ao criar ou em "Regenerar token", que invalida o anterior) e vale como **Administrador da empresa** quando enviado em `X-Api-Key`. Desativar o usuário derruba o token. A deduplicação só existe para usuário de integração.
- **Integrações e aplicativos:** lista (somente leitura) das integrações cadastradas, mais a configuração da assinatura eletrônica (área de outro roteiro). Integração, fluxo e mapeamento são criados pela API OData (`Integracoes`, `Integracoes@Fluxos`, `Integracoes@Mapeamentos`). O **webhook de entrada** `POST /integracoes/callback/{chave}` aplica o fluxo de entrada ligado: mapeia o JSON para Cliente, Negócio ou Produto, cria ou atualiza pela chave de duplicidade (`ChaveExterna`), e registra um log de cada chamada. Chave errada ou integração desligada responde 404.
- **Chave externa de registros mesclados (11.5):** ao mesclar dois clientes, a chave externa do que sai fica guardada; se o ERP ainda mandar essa chave, o webhook atualiza o cliente que ficou, sem criar outro.
- **Agenda `.ics` (11.4):** em **Minha conta > Assinar minha agenda**: "Gerar link da agenda", "Copiar link", "Gerar novo link" e "Revogar". O link é secreto, sem login, e traz as atividades **do dono** que estão abertas e têm data, mais as concluídas nos últimos 30 dias (até 2.000), no fuso da conta. Revogado ou desconhecido responde 404. No formulário de uma atividade com data, o botão **"Adicionar à agenda"** baixa o `.ics` só dela, com link para o negócio ou cliente.

### 2.5 Importação de dados (paridade 11.1)

**Onde:** Configurações > Integrações > **Importação de dados**. Duas abas: "Nova importação" e "Histórico".

- **Assistente em 5 passos:** Entidade (Clientes, Contatos, Produtos, Negócios; "Baixar modelo de ...") > Arquivo > Colunas > Validação > Importação.
- **Arquivo:** CSV de até **5 MB** e **10.000 linhas**, cabeçalho na primeira linha, UTF-8 ou Windows-1252, separador `;`, `,` ou tabulação. Recusa outra extensão, arquivo vazio, arquivo só com cabeçalho e arquivo binário. Nada é gravado em disco.
- **Colunas:** o servidor sugere o destino pelo nome da coluna ("Usar sugestão" e "Limpar"). Campos obrigatórios (Nome; Cliente e Título nos negócios) precisam estar mapeados. Campos personalizados aparecem em "Campos personalizados". Campos de data relativa, consentimento e assinatura ficam de fora, com aviso.
- **Validação:** conta linhas válidas e com erro; lista linha, campo, problema e valor informado. Referências (cliente, família, etapa, moeda, responsável) são pelo **nome já cadastrado**.
- **Importação:** roda em segundo plano, em lotes de 200, com barra de progresso. Opções para registro que já existe: **Criar todos**, **Ignorar** ou **Atualizar** (célula vazia não apaga dado), identificando o registro por e-mail, documento, código ou nome. Linhas inválidas são puladas e vão para o **relatório de erros** (CSV). Status final: Concluída, Concluída com erros ou Falhou.
- **Histórico:** data, dados, arquivo, responsável, situação, linhas, importadas, erros e download do relatório. Uma importação que fica "Processando" por mais de 1 hora (servidor reiniciado) é marcada como Falhou.
- **Permissão:** exige a entidade "Importação" na matriz do perfil e, para gravar, a permissão de criar (e editar, no modo Atualizar) na entidade de destino. O Vendedor padrão não tem acesso. Existe ainda a permissão geral "Importar planilhas" (perfis personalizados).

### 2.6 Importar da Ploomes

**Onde:** Configurações > Integrações > **Importar da Ploomes**. O administrador informa a API Key (`User-Key`) da Ploomes, escolhe a entidade e marca os campos. O sistema cria os **campos personalizados** correspondentes (tipo, obrigatório, tamanho, fórmulas de cálculo, visibilidade e bloqueio), pula os que já existem pelo nome e informa "importados / já existentes / erros".

Atenção (divergência, seção 7): isto **não importa clientes, negócios ou outros registros**, só a definição dos campos. A chamada à Ploomes sai do navegador, com a chave guardada no `localStorage`.

Há também, em Configurações > Propostas e vendas > Modelos de documento, o botão que **importa o modelo de proposta da Ploomes** ("Proposta Comercial 3.0", a partir da pasta `HTML ploomes` do servidor). Só administrador; se o modelo já existe, devolve "Modelo já existe.".

### 2.7 Consulta de CNPJ (BrasilAPI)

Em **Clientes > Novo cliente**, ao sair do campo CNPJ com 14 dígitos válidos, o sistema consulta a BrasilAPI e preenche razão social, nome, e-mail, telefone, CEP, endereço, cidade e estado **só nos campos vazios**, com o aviso "Dados preenchidos pela Receita (situação: ...). Confira antes de criar." CNPJ inválido responde 400 sem consultar; não encontrado, 404; serviço fora do ar, 502 (a tela avisa e deixa preencher à mão). Exige poder ver clientes. Só existe no cadastro novo, não na edição.

---

## 3. Configuração necessária em produção

| Chave / conta | Para quê |
|---|---|
| `Email:Smtp` (Host, porta, usuário, senha, remetente) | Ação "Enviar e-mail" das automações. Sem isso a ação falha com "O envio de e-mail não está configurado no servidor" |
| `App:UrlPublica` | Link do registro dentro do `.ics`; endereço mostrado nas URLs públicas (RD Station, agenda) |
| `DataProtection:Pasta` (persistente) | Cifra dos segredos dos REST hooks. Sem pasta persistente, os segredos se perdem a cada publicação |
| Fuso da conta (Dados da empresa) | Horário do gatilho "Periodicamente" e das datas do `.ics` |
| Serviços em segundo plano ativos (processador de automações, agendador, entregador de hooks) | Fila de automações, gatilho periódico e REST hooks. Se o processo estiver parado, a fila só cresce |
| Saída para a internet do servidor para `brasilapi.com.br` | Consulta de CNPJ |
| Pasta `HTML ploomes` no servidor | Só para importar o modelo de proposta da Ploomes |
| Conta do RD Station Marketing (cliente) | Cadastrar a URL do webhook de conversão |
| Conta do Zapier, Make ou n8n (cliente) | Assinar os hooks com uma chave de API |
| API Key da Ploomes (cliente) | Importar campos da Ploomes |
| Atrás de balanceador: cabeçalhos encaminhados (`X-Forwarded-For`) | Limite de taxa do RD Station por IP real |

---

## 4. Roteiro de aceite do cliente

Convenções: "admin" = `admin@astcomercial.com` / `admin123`. Vendedores = `carlos@`, `wania@`, `rafael@`, `juliana@astcomercial.com` / `Demo@2026!`. As automações rodam em segundo plano; depois de disparar o evento, espere até 5 segundos antes de conferir o efeito. **Use um título com uma marca única** (por exemplo `ACEITE-0412`) nas condições, para não afetar negócios reais.

Cobertura: `int` = teste de integração em `tests/AST.Comercial.Tests/Integracao`; `e2e` = Playwright em `AST.Comercial.Web/e2e`; `vitest` = `AST.Comercial.Web/src/**/__tests__`.

### Bloco A. Automações: cadastro

#### AUT-01 Criar automação "Negócio criado" com filtro e ação "Criar tarefa"
- **Objetivo:** configurar uma regra pela tela e ver o servidor aplicá-la só ao negócio certo.
- **Pré-condições:** admin. Vendedor `carlos@` como responsável do negócio.
- **Passos:**
  1. Configurações > Automações. Na lista "Entidades", clique em **Negócio**.
  2. **Nova automação**. Nome: `Aceite 01`. "Quando executar": **Criado**.
  3. Em Filtro, **Adicionar condição**: Campo `Titulo`, Operador **Contém**, Valor `ACEITE-01`.
  4. Em Ações, escolha **Criar tarefa**, **Adicionar ação**. Título da tarefa `Ligar ACEITE-01`, Prazo em dias `2`.
  5. **Salvar**.
  6. Crie dois negócios (Negócios > Novo): `Grande ACEITE-01` e `Outro negócio`, o primeiro com Carlos como responsável.
  7. Abra Atividades.
- **Resultado esperado:** aparece "Automação salva." e a automação na lista. Só existe a tarefa `Ligar ACEITE-01` ligada ao negócio `Grande ACEITE-01`, com vencimento em 2 dias e Carlos como responsável. `Outro negócio` não gera tarefa.
- **Cobertura:** e2e `automacoes.e2e.ts` "cria pela tela com filtro e ação, e a regra vale no servidor"; int `AutomacoesTests.Negocio_criado_que_passa_no_filtro_gera_tarefa`, `AutomacoesAcoesTests.Tarefa_herda_o_responsavel_colaborador_entra_e_responsavel_muda`. Ver o efeito em tempo real na tela: manual (o e2e não roda o processador).

#### AUT-02 Validação ao salvar
- **Objetivo:** o sistema não salva automação incompleta ou perigosa.
- **Pré-condições:** admin.
- **Passos:** (a) **Nova automação** e **Salvar** sem preencher. (b) Crie uma ação **Chamar webhook** com URL `http://localhost/teste` e salve. (c) Crie uma ação **Enviar e-mail** sem assunto.
- **Resultado esperado:** (a) alerta "Corrija antes de salvar" com "Informe o nome da automação." e "Adicione ao menos uma ação.". (b) Recusa dizendo que a URL aponta para host local ou privado. (c) Recusa pedindo o assunto. Nada é gravado.
- **Cobertura:** e2e `automacoes.e2e.ts` "validação lista o que falta sem enviar"; int `AutomacoesTests.Automacao_invalida_da_422_com_a_lista_de_erros`, `AutomacoesTests.Webhook_para_endereco_interno_e_recusado`, `EmailAutomacaoEAprovacaoTests.Validacao_do_email_e_do_gatilho_periodico`, `AutomacoesAcoesTests.Acoes_novas_validam_as_referencias`.

#### AUT-03 Descartar edição
- **Objetivo:** não perder nem salvar sem querer.
- **Passos:** **Nova automação**, digite um nome, clique **Cancelar**. Escolha **Continuar editando**. Clique **Cancelar** de novo e **Descartar**.
- **Resultado esperado:** o primeiro aviso mantém o nome digitado; o segundo fecha o painel sem salvar.
- **Cobertura:** e2e `automacoes.e2e.ts` "descartar edição pede confirmação".

#### AUT-04 Ativar e desativar
- **Objetivo:** pausar uma regra sem apagar.
- **Passos:** na lista, clique no interruptor "Desativar Aceite 01"; crie um negócio com `ACEITE-01` no título; religue em "Ativar Aceite 01".
- **Resultado esperado:** "Automação desativada." e o negócio criado nesse período **não** gera tarefa; "Automação ativada." e os próximos voltam a gerar. Itens pendentes da fila de uma automação desativada são cancelados.
- **Cobertura:** e2e `automacoes.e2e.ts` "desativa e reativa pelo interruptor"; int `AutomacoesTests.Automacao_desativada_nao_dispara`.

#### AUT-05 Acesso restrito
- **Objetivo:** vendedor não mexe nas regras da empresa.
- **Passos:** entre como `carlos@` e abra `/admin/automacoes`; tente também pela API.
- **Resultado esperado:** a tela redireciona para fora de Configurações; a API responde 403 ("Sem permissão") em criar, ver, ver histórico, ver a fila, ativar, desativar e excluir.
- **Cobertura:** e2e `automacoes.e2e.ts` "Automações como vendedora: não entra na tela"; int `AutomacoesTests.Vendedor_nao_cria_automacao`, `AceiteAutomacoesTests.Vendedor_nao_ve_fila_nem_historico_nem_catalogo_de_automacoes`.

### Bloco B. Automações: gatilhos e filtros

#### AUT-06 Filtros em blocos (E dentro do bloco, OU entre blocos)
- **Objetivo:** combinar condições como o gestor pensa: "valor alto **ou** cliente VIP".
- **Passos:** em Negócio, nova automação "Criado" com ação **Criar tarefa** `Passou ACEITE-06`. **Bloco 1:** Título contém `ACEITE-06` **E** Valor maior que `10000`. **Adicionar bloco (OU)**; **Bloco 2:** Título contém `ACEITE-06` **E** Título contém `VIP`. Crie `Grande ACEITE-06` (R$ 20.000), `Pequeno VIP ACEITE-06` (R$ 100) e `Pequeno ACEITE-06` (R$ 100).
- **Resultado esperado:** tarefa nos dois primeiros negócios; nenhuma no terceiro. Botões "Duplicar bloco" e "Remover bloco" funcionam.
- **Cobertura:** int `AceiteAutomacoesTests.Filtros_em_blocos_sao_E_dentro_do_bloco_e_OU_entre_blocos`. Montar o bloco 2 pela tela: manual (sem e2e).

#### AUT-07 Condição por fórmula
- **Objetivo:** regra mais fina que os operadores simples.
- **Passos:** na condição, escolha o campo **Fórmula (verdadeiro ou falso)**, clique em "Escrever fórmula" e digite `$registro.Valor > 5000 && $registro.Titulo.includes('ACEITE-07')`. Teste também uma fórmula com erro de sintaxe.
- **Resultado esperado:** fórmula verdadeira executa; falsa não executa; fórmula inválida é recusada ao salvar; erro em tempo de execução conta como falsa e a mensagem aparece no histórico.
- **Cobertura:** int `InteracoesMarcadoresAutomacaoTests.Condicao_por_formula_verdadeira_executa_e_falsa_nao_executa`, `Condicao_por_formula_mistura_com_filtro_comum_em_outro_bloco_por_OU`, `Condicao_por_formula_com_erro_conta_como_falsa_e_registra_a_mensagem`, `Condicao_por_formula_com_repeticao_sem_fim_estoura_o_tempo_e_conta_como_falsa`, `Formula_de_condicao_com_sintaxe_invalida_ou_vazia_e_recusada_ao_salvar`, `Formula_de_condicao_aparece_no_catalogo_como_operador`.

#### AUT-08 Gatilho "Editado"
- **Objetivo:** reagir a cada alteração do registro.
- **Passos:** automação de Negócio, gatilho **Editado**, filtro Título contém `ACEITE-08`, ação **Criar tarefa** `Revisar ACEITE-08`. Crie o negócio e depois altere o valor duas vezes.
- **Resultado esperado:** nenhuma tarefa na criação; uma tarefa a cada edição salva (duas, ao final).
- **Cobertura:** int `AceiteAutomacoesTests.Editado_dispara_a_cada_edicao_e_nao_na_criacao_sem_passar_pela_tela`, `AutomacoesAcoesTests.Concluir_tarefa_no_negocio_conclui_as_abertas_dele`. e2e `automacoes-acoes.e2e.ts` cobre a configuração da tela com gatilho Editado.

#### AUT-09 Gatilho "Etapa mudou" com filtro por etapa
- **Objetivo:** agir quando o negócio chega a uma etapa específica.
- **Passos:** Configurações > Funis, abra o funil e, na linha da etapa desejada, clique em **"Configurar automações da etapa ..."** (ícone de varinha). A lista abre filtrada por essa etapa ("Automações da etapa ...") e **Nova automação** já vem como "Etapa mudou" com a condição `EtapaId` dessa etapa. Ação: **Criar tarefa**. Mova um negócio para essa etapa e para outra.
- **Resultado esperado:** só a chegada à etapa escolhida dispara. O campo `EtapaId` do filtro mostra a lista de etapas.
- **Cobertura:** int `FunilOpcoesTests.Etapa_mudou_filtra_pela_etapa_de_destino_com_o_campo_EtapaId`, `AutomacoesAcoesTests.Mover_etapa_dispara_etapa_mudou_em_cascata_com_origem_e_profundidade`. Atalho a partir do funil: manual.

#### AUT-10 Gatilho "Periodicamente" no fuso da conta
- **Objetivo:** rotina diária sem registro.
- **Passos:** em Negócio, gatilho **Periodicamente**, horário `07:30`. Ação **Criar tarefa** `Rotina ACEITE-10`. Tente adicionar a ação **Mover etapa** (deve ser recusada) e **Enviar e-mail** para "Responsável" (recusado: sem registro, só usuário fixo ou e-mails digitados). Troque o fuso da conta e abra a automação de novo.
- **Resultado esperado:** o horário vale no relógio da conta ("Horário (fuso) *"); a "próxima execução" acompanha a troca de fuso; no horário, uma tarefa sem negócio nem cliente é criada, uma vez por dia.
- **Cobertura:** int `AceiteAutomacoesTests.Periodicamente_executa_sem_registro_e_cria_a_tarefa_no_nome_do_sistema`, `ContaEUsuariosTests.Periodicamente_usa_o_relogio_da_conta_e_acompanha_a_troca_de_fuso`, `EmailAutomacaoEAprovacaoTests.Validacao_do_email_e_do_gatilho_periodico`; unitário `FusoHorarioTests`. **Manual:** esperar o horário real do agendador (verificação a cada minuto).

#### AUT-11 Gatilho "Vencido"
- **Objetivo:** cobrar negócio parado além do prazo da etapa.
- **Passos:** em Funis, defina "dias para expirar" na etapa. Automação de Negócio, gatilho **Vencido**, filtro `EtapaId` igual à etapa, ação **Criar tarefa**.
- **Resultado esperado:** dispara uma vez por entrada na etapa, só para negócio aberto com prazo estourado.
- **Cobertura:** int `FunilOpcoesTests.Vencido_sai_uma_vez_por_entrada_na_etapa_e_so_para_negocio_aberto_com_prazo`, `Gatilho_Vencido_aceita_automacao_de_negocio_e_roda_com_filtro_por_etapa`.

#### AUT-12 Etiqueta adicionada e removida
- **Objetivo:** reagir ao uso de uma etiqueta específica.
- **Passos:** crie as etiquetas `Quente` e `Frio`. Automação de Negócio, gatilho **Etiqueta adicionada**, filtro `EtiquetaId` (aparece como "EtiquetaId (a etiqueta do evento)") igual a `Quente`, ação **Criar tarefa**. Aplique `Frio`, depois `Quente`, e retire `Quente` (com outra automação em "Etiqueta removida").
- **Resultado esperado:** só `Quente` dispara a primeira; a remoção dispara a segunda.
- **Cobertura:** int `InteracoesMarcadoresAutomacaoTests.Etiqueta_adicionada_pela_tela_dispara_so_para_a_etiqueta_do_filtro`, `Etiqueta_removida_pela_tela_dispara_o_gatilho_de_remocao`.

#### AUT-13 Gatilhos de proposta
- **Objetivo:** acompanhar a proposta do envio à resposta.
- **Passos:** automação de Proposta com **Proposta enviada** (ação **Adicionar etiqueta** `Enviada`) e outra com **Proposta visualizada** (etiqueta `Vista`), ambas com Título contém `ACEITE-13`. Crie a proposta, **Compartilhar**, e depois abra o link público em janela anônima duas vezes.
- **Resultado esperado:** "Enviada" aparece ao compartilhar; "Vista" aparece só na **primeira** abertura; a segunda não dispara de novo. Vencendo (3 dias antes) e expirada saem uma vez e voltam se a validade mudar.
- **Cobertura:** int `AceiteAutomacoesTests.Proposta_visualizada_dispara_so_na_primeira_abertura_do_link`, `PropostasAceiteTests.Vencendo_e_expirada_saem_uma_vez_e_voltam_se_a_validade_mudar`, `AssinaturaEletronicaTests` (aprovada, exige Chromium).

#### AUT-14 Impedir cascata e limite de profundidade
- **Objetivo:** evitar laços infinitos entre automações.
- **Passos:** crie 5 etiquetas (`Elo 0` a `Elo 4`) e 5 automações encadeadas: "Negócio criado" aplica `Elo 0`; "Etiqueta adicionada = Elo 0" aplica `Elo 1`; e assim por diante até `Elo 4`. Crie um negócio. Em outra automação, marque **Impedir disparo por outras automações**.
- **Resultado esperado:** o negócio recebe `Elo 0` a `Elo 3`; `Elo 4` **não** é aplicado (a cadeia para no quarto elo). Uma automação com "Impedir disparo por outras automações" não roda quando o evento veio de outra automação. Uma automação nunca dispara a si mesma.
- **Cobertura:** int `AceiteAutomacoesTests.Cadeia_de_automacoes_para_no_limite_de_profundidade`, `InteracoesMarcadoresAutomacaoTests.Etiqueta_adicionada_pela_automacao_dispara_outra_e_respeita_impedir_cascata`, `Automacao_de_etiqueta_adicionada_nao_dispara_a_si_mesma`.

### Bloco C. Automações: ações

#### AUT-15 Tudo ou nada
- **Objetivo:** uma ação que falha não deixa a metade feita.
- **Passos:** num funil com checklist obrigatório na etapa de entrada, crie automação "Criado" com ação 1 **Criar tarefa** `Antes` e ação 2 **Mover etapa** para a etapa seguinte. Crie o negócio sem cumprir o checklist.
- **Resultado esperado:** o negócio fica na etapa; a tarefa `Antes` **não** existe; o histórico mostra "Falha" com "Recusada pela regra: ..." e a fila marca "Falha definitiva" (não tenta de novo).
- **Cobertura:** int `AutomacoesAcoesTests.Mover_etapa_respeita_o_checklist_e_nao_repete_quando_a_regra_recusa`, `EmailAutomacaoEAprovacaoTests.Falha_de_outra_acao_desfaz_tudo_e_nenhum_email_sai`.

#### AUT-16 Mover etapa, alterar status, ganhar e perder com motivo
- **Objetivo:** automatizar o fechamento respeitando as regras do funil.
- **Passos:** automações "Criado" com **Perder negócio** (com e sem motivo) num funil que exige motivo; **Alterar status** para Ganho; **Ganhar negócio** num funil que não permite ganhar.
- **Resultado esperado:** perder sem motivo é recusado ("motivo"); com motivo, o negócio fica Perdido com o motivo e a data de fechamento; alterar status para Ganho ganha pelas regras; funil com "pode ganhar/perder" desligado recusa.
- **Cobertura:** int `AutomacoesAcoesTests.Perder_exige_o_motivo_do_funil_e_alterar_status_ganha_pelas_regras`, `FunilOpcoesTests.Automacoes_de_ganhar_perder_e_alterar_status_respeitam_as_opcoes_do_funil`; e2e `automacoes-acoes.e2e.ts` "configura perder com motivo, colaborador e campo personalizado".

#### AUT-17 Tarefas, colaborador e responsável
- **Objetivo:** distribuir trabalho automaticamente.
- **Passos:** automação "Criado" com: **Criar tarefa** (herda o responsável do negócio); outra tarefa com responsável `Dora`; **Adicionar colaborador** `Bruno`; **Alterar responsável** `Caio` (use usuários reais da empresa). Em outra automação use **Criar tarefa** com "Não criar se já houver tarefa aberta igual" e **Concluir tarefa** num gatilho "Editado".
- **Resultado esperado:** tarefa 1 com o responsável do negócio, cliente e descrição; tarefa 2 com a Dora; Bruno aparece como colaborador; o responsável final é o Caio. Com "Não repetir", a segunda tarefa igual **não** é criada; sem a opção, é criada. **Concluir tarefa** fecha as abertas do negócio.
- **Cobertura:** int `AutomacoesAcoesTests.Tarefa_herda_o_responsavel_colaborador_entra_e_responsavel_muda`, `Criar_tarefa_com_nao_repetir_nao_duplica_a_tarefa_aberta`, `Concluir_tarefa_no_negocio_conclui_as_abertas_dele`.

#### AUT-18 Editar dados
- **Objetivo:** preencher campos automaticamente.
- **Passos:** ação **Editar dados**; em "Campo da alteração 1" escolha um campo personalizado e digite o valor; escolha também "PrevisaoFechamento". Tente alterar `StatusId`.
- **Resultado esperado:** o campo personalizado e a previsão são gravados no negócio criado; `StatusId` não aparece na lista (o status só muda por Ganhar, Perder ou Alterar status); pela API é recusado com a mensagem "Ganhar, Perder ou Alterar status".
- **Cobertura:** int `AutomacoesAcoesTests.Editar_dados_grava_campo_personalizado_e_recusa_status_do_negocio`; e2e `automacoes-acoes.e2e.ts`.

#### AUT-19 Etiquetas e "Registrar no histórico" com tipo
- **Objetivo:** deixar rastro do que a automação fez.
- **Passos:** ação **Adicionar etiqueta** `VIP`; ação **Registrar no histórico** com descrição `Cadastro conferido` e tipo `Visita` (e outra deixando "Tipo padrão"). Tente escolher uma etiqueta que não vale para a entidade.
- **Resultado esperado:** a etiqueta aparece no registro; a linha do tempo mostra o registro com o tipo escolhido (ou Nota, o padrão). Etiqueta fora do "Vale para" é recusada ao salvar e ao executar.
- **Cobertura:** int `AutomacoesTests.Acao_de_etiqueta_e_execucao_fica_registrada`, `InteracoesMarcadoresAutomacaoTests.Acao_criar_registro_de_interacao_grava_o_tipo_configurado_ou_o_padrao`, `Acao_de_interacao_recusa_tipo_de_outra_empresa`, `Etiqueta_fora_da_entidade_e_recusada_ao_salvar_e_ao_executar_a_automacao`.

#### AUT-20 Chamar webhook com proteção SSRF
- **Objetivo:** integrar com outro sistema sem abrir a rede interna.
- **Passos:** ação **Chamar webhook** com URL `https://webhook.site/...` (um endereço seu) e corpo `{"negocio":"$negocio.Titulo"}`. Tente `http://localhost`, `http://169.254.169.254/` e `http://192.168.0.10/`.
- **Resultado esperado:** o endereço público recebe a chamada e o histórico mostra "OK (HTTP 200)". Os endereços internos são recusados ao salvar. Se um endereço mudar para a rede interna depois de salvo, a execução falha com "Webhook bloqueado".
- **Cobertura:** int `AutomacoesTests.Webhook_para_endereco_interno_e_recusado`, `AceiteAutomacoesTests.Webhook_com_destino_interno_gravado_no_banco_e_bloqueado_na_execucao`. **Manual:** chamada a destino público real (depende de internet e de um endereço de teste).

#### AUT-21 Enviar e-mail com variáveis e sem reenvio
- **Objetivo:** avisar pessoas com o texto montado a partir do registro.
- **Pré-condições:** SMTP configurado (em desenvolvimento, Mailpit em `http://localhost:8025`).
- **Passos:** ação **Enviar e-mail**, "Enviar para" **Responsável do registro**, assunto `Novo negócio: $negocio.Titulo`, mensagem `Olá $usuario.Nome, o negócio $negocio.Titulo de $cliente.Nome foi criado.` (use o painel "Variáveis disponíveis"). Crie um negócio cujo título contenha `<b>`.
- **Resultado esperado:** o e-mail chega com as variáveis trocadas e o `<b>` do título aparece como texto, sem virar negrito. Cliente sem e-mail: a ação é ignorada sem falhar. Se o servidor recusar o e-mail, a execução fica "Falha" e as outras ações **não** são repetidas.
- **Cobertura:** int `EmailAutomacaoEAprovacaoTests.Enviar_email_troca_as_variaveis_e_escapa_o_html_dos_valores`, `Enviar_email_escolhe_responsavel_cliente_e_contato_do_registro`, `Enviar_email_sem_endereco_do_cliente_e_ignorado_sem_falhar`, `Enviar_email_para_usuario_fixo`, `Email_recusado_pelo_servidor_registra_a_falha_sem_repetir_as_acoes`, `Catalogo_marca_a_acao_como_implementada_e_lista_as_variaveis`. **Manual:** entrega na caixa real do cliente (SES).

### Bloco D. Acompanhamento

#### AUT-22 Automações em execução (fila)
- **Objetivo:** ver o que está esperando ou falhou.
- **Passos:** crie um negócio que dispare uma automação e abra Configurações > **Automações em execução**. Use o filtro "Status". Provoque uma falha (AUT-15) e procure o item.
- **Resultado esperado:** o item aparece com o nome da automação, o gatilho e a entidade corretos (por exemplo "Etiqueta adicionada" e "Negócio"; **Periodicamente não pode aparecer como "Etiqueta removida"**), passa de "Pendente" a "Concluído" e, na falha por regra, fica "Falha definitiva" com o erro sob o nome. A página se atualiza sozinha a cada 10 s.
- **Cobertura:** int `AceiteAutomacoesTests.Fila_lista_os_itens_com_status_e_gatilho_em_numero_como_a_tela_espera`, `Numeros_dos_enums_que_a_tela_da_fila_decodifica_nao_mudam`; vitest `filaEnums.spec.ts`. A tela em si: manual.

#### AUT-23 Histórico de execuções
- **Objetivo:** saber o que cada automação fez.
- **Passos:** na lista, clique em "Histórico de Aceite 06"; filtre por **Sucesso** e por **Filtro não atendido**; expanda uma linha.
- **Resultado esperado:** cada execução mostra status, início, duração, registro e quem disparou; a expandida mostra os detalhes das ações ou "Filtros não satisfeitos". Automação de outra empresa não aparece (404).
- **Cobertura:** int `AceiteAutomacoesTests.Historico_filtra_por_status_e_so_vale_para_automacao_da_propria_empresa`, `AutomacoesTests.Acao_de_etiqueta_e_execucao_fica_registrada`. A tela do painel: manual.

### Bloco E. Etiquetas e tipos de interação

#### AUT-24 Tipos de interação
- **Objetivo:** classificar o histórico do jeito da empresa.
- **Passos:** Configurações > Tipos de interação. Crie `Visita técnica`, troque o padrão para ele e depois volte para `Nota`. Exclua um tipo que já tem registros.
- **Resultado esperado:** a empresa já tem os tipos iniciais, com Nota como padrão; só um padrão por vez; ao excluir, os registros passam para outro tipo; o padrão não se exclui. Só o autor ou o administrador edita ou exclui uma interação.
- **Cobertura:** int `InteracoesMarcadoresAutomacaoTests.Empresa_tem_os_tipos_iniciais_de_interacao_com_nota_como_padrao`, `Cadastro_de_tipos_de_interacao_cria_edita_troca_o_padrao_e_exclui_movendo_os_registros`, `Migracao_*`; `PendenciasTecnicasLote3Tests.Interacao_so_o_autor_ou_o_administrador_edita_e_exclui`. A tela: manual.

#### AUT-25 Etiqueta com descrição e "Vale para"
- **Objetivo:** etiquetas organizadas por entidade.
- **Passos:** Configurações > Etiquetas > **Nova Etiqueta**. Salve vazio. Depois nome `Retorno em 30 dias`, descrição `Clientes que pediram retorno em 30 dias`, "Vale para" só **Negócio**. Salve. Abra um cliente e tente aplicar a etiqueta. Exclua a etiqueta.
- **Resultado esperado:** "Nome é obrigatório." no primeiro Salvar; depois "Etiqueta criada."; a etiqueta aparece na lista; ela é oferecida só em negócios e o servidor recusa aplicá-la a cliente; "Etiqueta excluída." Perfil sem a permissão "Configurar marcadores" vê a lista mas não cria, edita nem exclui; todos os perfis com acesso ao registro continuam podendo **aplicar** etiquetas.
- **Cobertura:** e2e `aceite-automacoes.e2e.ts` "AUT-25 cria etiqueta com descrição e "Vale para" só em negócio, e a exclui"; int `InteracoesMarcadoresAutomacaoTests.Etiqueta_guarda_descricao_e_vale_para_e_recusa_entidade_invalida`, `Etiqueta_fora_da_entidade_e_recusada_pela_tela`, `ContaEUsuariosTests.Etiquetas_desligado_recusa_criar_editar_e_excluir_marcadores_mas_nao_aplicar`, `MetasEtiquetasTests.Vendedor_etiqueta_o_seu_negocio`.

### Bloco F. Integrações

#### AUT-26 RD Station: webhook, mapeamento, duplicidade e idempotência
- **Objetivo:** todo lead do RD vira cliente, contato e negócio, uma vez só.
- **Passos:** Configurações > Integrações prontas > aba **RD Station** > **Nova conexão**: nome, funil, etapa, responsável (teste "rodízio" com dois usuários), etiqueta, "Cliente ou contato que já existe". **Copiar URL**. Envie um lead de teste com `curl -X POST <URL> -H "Content-Type: application/json" -d '{"leads":[{"uuid":"lead-1","email":"lead1@teste.com","name":"Lead Um","company":"Empresa Um"}]}'`. Repita o mesmo envio. Envie outro lead com o mesmo e-mail e uuid diferente. Use **Gerar nova URL** e chame a antiga.
- **Resultado esperado:** o primeiro envio responde `{"recebido":true,"criados":...}` e cria cliente `Empresa Um`, contato `Lead Um` e negócio na etapa escolhida; o segundo envio não cria nada de novo (mesmo lead e mesma conversão); o outro lead reaproveita cliente e contato e cria só o negócio; a URL antiga responde 404, assim como conexão desativada; JSON malformado, 400; formato sem `leads`, 422. Só administrador acessa a configuração.
- **Cobertura:** int `IntegracoesProntasTests.Rd_cria_cliente_contato_negocio_e_nota_com_o_mapeamento`, `Rd_deduplica_por_email_e_por_cnpj_e_cria_so_o_negocio`, `Rd_e_idempotente_por_lead_e_conversao`, `Rd_token_errado_ou_conexao_desligada_responde_404_e_formato_invalido_422`, `Rd_rodizio_alterna_os_responsaveis_e_a_configuracao_exige_administrador`, `Rd_valida_funil_etapa_e_mapeamento_na_configuracao`; vitest `integracoesProntas.spec.ts`. **Manual (conta real do RD Station Marketing):** em RD Station Marketing > Integrações > Webhooks, cadastre a URL como gatilho de "Conversão"; converta um lead de teste numa landing page; confira o cliente, o contato e o negócio no CRM. O formato real do JSON do RD precisa ser conferido nesse passo (`Application/IntegracoesProntas/RdStationPayload.cs`).

#### AUT-27 Usuário de integração: token e deduplicação
- **Objetivo:** dar a um sistema externo um acesso próprio, que se revoga.
- **Passos:** Configurações > **Usuários de integração** > **Novo usuário de integração** (nome `ERP`, e-mail `erp@integracoes.teste`, marque "Ao criar cliente ou contato, usar o existente com o mesmo CNPJ/CPF ou e-mail"). Copie o token mostrado e chame `curl -H "X-Api-Key: <token>" <URL>/odata/Clientes?$top=1`. Use **Regenerar token** e chame de novo com o token antigo. **Desativar** o usuário.
- **Resultado esperado:** o token novo funciona com acesso de Administrador da empresa; o antigo responde 401 depois de regenerar; usuário desativado responde 401. Com a opção ligada, criar um cliente com o mesmo CNPJ/e-mail por esse token **reaproveita** o cadastro. Regenerar token de usuário que não é de integração responde "Apenas usuários de integração...".
- **Cobertura:** int `AceiteIntegracoesTests.Token_do_usuario_de_integracao_vale_como_administrador_e_so_o_ultimo_token_funciona`, `IntegracoesProntasTests.Usuario_de_integracao_com_deduplicacao_reaproveita_cliente_e_contato`, `Opcao_de_deduplicacao_e_gravada_so_para_usuario_de_integracao`.

#### AUT-28 Chaves de API (`X-Api-Key`)
- **Objetivo:** acesso por chave com as permissões do usuário de integração, revogável.
- **Passos:** Integrações prontas > aba **Chaves de API** > **Nova chave** (nome `Zapier`, escolha o usuário de integração) > **Criar chave**. Copie a chave e clique **Já guardei**. Chame `curl -H "X-Api-Key: <chave>" <URL>/odata/Clientes?$top=1`. Clique em "Revogar Zapier" e **Revogar**; chame de novo.
- **Resultado esperado:** a chave `astk_...` só aparece uma vez (a lista mostra só o começo); a chamada responde 200; a linha mostra "Ativa"; depois de revogar mostra "Revogada em ..." e a chamada responde 401. Chave de usuário inativo é recusada. A chave não passa das permissões do perfil do usuário de integração. Uma empresa não vê nem revoga as chaves da outra.
- **Cobertura:** e2e `aceite-automacoes.e2e.ts` "AUT-28 cria chave de API..."; int `IntegracoesProntasTests.Chave_de_api_aparece_uma_vez_guarda_so_o_hash_e_autentica_nas_rotas_odata`, `Chave_revogada_ou_de_usuario_inativo_e_recusada`, `Chave_respeita_as_permissoes_do_usuario_de_integracao`, `Chaves_sao_isoladas_por_empresa`.

#### AUT-29 Importação pelo assistente
- **Objetivo:** trazer clientes de uma planilha.
- **Pré-condições:** admin. Planilha `clientes.csv` com `Nome;E-mail` e duas linhas.
- **Passos:** Configurações > Importação de dados. "Clientes" > **Continuar**. Envie o arquivo > **Continuar**. Confira as colunas (Nome, E-mail sugeridos) > **Validar**. **Continuar**. Deixe "Criar todos" e clique **Importar 2 linhas**. Abra a aba **Histórico**.
- **Resultado esperado:** "Nenhum erro encontrado. O arquivo está pronto para importar."; barra de progresso; "Importação concluída sem erros."; os dois clientes existem em Clientes; o histórico mostra o arquivo com "Concluída".
- **Cobertura:** e2e `aceite-automacoes.e2e.ts` "AUT-29 importa clientes de uma planilha CSV pelo assistente e vê no histórico"; int `AceiteImportacaoTests.Importacao_grava_as_linhas_validas_registra_no_historico_e_gera_o_relatorio_de_erros`.

#### AUT-30 Importação: validação, duplicidade, relatório e recusas
- **Objetivo:** a planilha com problema não suja a base.
- **Passos:** (a) Importe um arquivo com uma linha sem nome, uma com e-mail `ruim` e uma com CNPJ de 3 dígitos; veja a validação. (b) Importe com a opção "Ignorar" e depois "Atualizar", identificando por **E-mail**. (c) Tente enviar `.xlsx`, arquivo vazio, só cabeçalho e arquivo com mais de 10.000 linhas. (d) Importe produtos com preço `1.234,56` e negócios pelo nome do cliente. (e) Entre como `carlos@` (Vendedor).
- **Resultado esperado:** (a) a validação mostra linha, campo, problema e valor; ao importar, só as válidas entram e o status é "Concluída com erros", com **"Baixar relatório de erros"** (CSV). (b) "Ignorar" não muda nada; "Atualizar" muda o nome do cliente existente e não cria repetido; o assistente informa quantas linhas já existem. (c) Cada arquivo é recusado com a mensagem do motivo ("extensão .csv", "vazio", "só o cabeçalho", "mais de 10.000 linhas"). (d) Preço vira 1.234,56; negócio sem cliente cadastrado entra como erro "não encontrado(a). Cadastre antes de importar." (e) O Vendedor padrão não acessa a importação (403 "Sem permissão para ver/criar Importações").
- **Cobertura:** int `AceiteImportacaoTests.Modelo_de_planilha_traz_o_cabecalho_de_cada_entidade_e_recusa_outras`, `Analise_sugere_o_mapeamento_pelo_cabecalho_e_oferece_as_chaves_de_duplicidade`, `Planilha_em_Windows_1252_com_acento_e_lida_certo`, `Validacao_aponta_a_linha_o_campo_e_o_valor_de_cada_erro`, `Duplicidade_por_email_ignora_ou_atualiza_o_que_ja_existe`, `Importa_produtos_com_preco_em_formato_brasileiro_e_negocios_pelo_nome_do_cliente`, `Arquivo_invalido_e_recusado_antes_de_ler_os_dados`, `Vendedor_padrao_nao_acessa_a_importacao`; `CamposRarosIntegracaoTests.Importacao_aceita_duracao_e_cor_e_avisa_dos_campos_que_ficam_de_fora`; `ContaEUsuariosTests.Importar_desligado_recusa_a_importacao_mas_nao_o_historico`. Arquivo de 10.000+ linhas e a tela do relatório: manual.

#### AUT-31 REST hooks para Zapier, Make e n8n
- **Objetivo:** o Zapier, o Make ou o n8n recebem os eventos do CRM com assinatura.
- **Passos:** com uma chave de API (AUT-28), assine: `curl -X POST <URL>/api/hooks -H "X-Api-Key: <chave>" -H "Content-Type: application/json" -d '{"entidade":"Negocio","evento":"Criado","url":"https://<seu-destino>"}'`. Guarde o `segredo` devolvido. Crie um negócio. Em Integrações prontas > **Zapier, Make e n8n**, clique em "Ver entregas de Criado". Tente assinar com `http://localhost/x`. Cancele a assinatura.
- **Resultado esperado:** o destino recebe um POST com `X-AST-Signature` válido (HMAC-SHA256 de `carimbo.corpo` com o segredo), `X-AST-Event` e `X-AST-Delivery`; a tela lista a entrega "Enviada"; destino que falha é repetido (1 min, 5 min, 30 min, 2 h, 6 h) e depois "Falhou" com o erro; destino que responde 410 cancela a assinatura; URL interna é recusada; só o dono (ou o administrador) cancela; revogar a chave cancela as assinaturas dela; `GET /api/hooks/amostra/{entidade}/{evento}` devolve um corpo de exemplo.
- **Cobertura:** int `IntegracoesProntasTests.Hook_assina_dispara_com_hmac_e_cancela`, `Hook_recusa_destino_interno_ou_invalido`, `Hook_valida_evento_e_so_o_dono_ou_o_admin_cancela`, `Hook_repete_com_espera_e_registra_a_falha`, `Hook_cancelado_pelo_destino_com_410`, `Hook_dispara_para_eventos_de_negocio_e_atividade_e_a_chave_revogada_cancela_as_assinaturas`, `Hook_amostra_traz_lista_com_o_corpo_de_exemplo_e_o_catalogo_de_eventos`; vitest `integracoesProntas.spec.ts` (exemplo de `curl`). **Manual (conta real do Zapier, Make ou n8n):** criar um gatilho "Webhook" que assina o evento com a chave de API e confirmar o recebimento e a validação da assinatura; os testes usam um destino falso.

#### AUT-32 Agenda pessoal `.ics` e "Adicionar à agenda"
- **Objetivo:** ver as atividades no Google Agenda ou no Outlook.
- **Passos:** (a) Entre como `carlos@`. Minha conta > **Assinar minha agenda** > **Gerar link da agenda** > **Copiar link**. Abra o link no navegador (baixa um `.ics`). (b) Em uma atividade com data, clique em **Adicionar à agenda**. (c) **Revogar** e abra o link de novo. (d) Peça o `.ics` de uma atividade de outro vendedor pelo endereço `/api/atividades/{id}/ics`.
- **Resultado esperado:** o calendário traz só as atividades do Carlos abertas e com data, mais as concluídas nos últimos 30 dias, no fuso da conta; o `.ics` da atividade tem título, descrição, cliente, negócio e link para abrir no sistema; depois de revogar o link responde 404; atividade sem data é recusada ("Defina a data..."); atividade que o usuário não pode ver responde 404.
- **Cobertura:** int `IntegracoesProntasTests.Agenda_ics_e_valido_traz_so_as_atividades_do_dono_e_o_token_revogado_da_404`, `Agenda_aplica_o_fuso_da_conta`, `Atividade_individual_vira_ics_com_link_para_o_registro`, `AceiteIntegracoesTests.Ics_de_uma_atividade_so_sai_para_quem_ve_a_atividade`. **Manual:** assinar o link no Google Agenda e no Outlook reais (o Google pode levar horas para atualizar).

#### AUT-33 Integrações e aplicativos: webhook de entrada e chave externa
- **Objetivo:** um sistema externo (ERP) cria e atualiza clientes sem duplicar, mesmo depois de uma mesclagem.
- **Pré-condições:** integração ligada, com fluxo de entrada por webhook e mapeamento `id` > ChaveExterna, `nome` > Nome, `contato.email` > Email (hoje configurada pela API; a tela só lista).
- **Passos:** `curl -X POST <URL>/integracoes/callback/<chave-webhook> -H "Content-Type: application/json" -d '{"id":"ERP-1","nome":"Cliente ERP","contato":{"email":"erp1@teste.com"}}'`. Repita com o mesmo `id` e outro nome. Mescle o cliente `ERP-1` em outro (Gestão de dados > Duplicados) e mande de novo o `id` `ERP-1`. Chame com uma chave inexistente.
- **Resultado esperado:** a primeira chamada cria o cliente e devolve `processado: true`; a segunda atualiza o mesmo cliente; depois da mesclagem, a chave antiga atualiza o cliente que ficou, sem criar outro; chave desconhecida ou integração desligada responde 404; JSON inválido, 400; corpo que não bate com o identificador do fluxo devolve `processado: false` e não grava; cada chamada gera um log. Em Integrações e aplicativos a integração aparece com o status "Ligado".
- **Cobertura:** int `AceiteIntegracoesTests.Webhook_de_entrada_cria_depois_atualiza_pela_chave_externa_e_registra_o_log`, `Webhook_com_chave_errada_integracao_desligada_ou_corpo_invalido_nao_grava_nada`, `Webhook_so_aplica_o_fluxo_cujo_identificador_bate_com_o_corpo`, `Webhook_com_a_chave_de_um_cliente_mesclado_atualiza_o_que_ficou_sem_criar_outro`, `MesclagemTests.Mescla_clientes_move_vinculos_sem_duplicar_e_registra_historico`, `Chave_externa_do_que_sai_e_guardada_quando_o_que_fica_ja_tem_a_dele`. A tela de lista: manual.

#### AUT-34 Consulta de CNPJ
- **Objetivo:** cadastrar cliente mais rápido.
- **Passos:** Clientes > **Novo**. Digite um CNPJ válido (por exemplo o da sua empresa) no campo CNPJ e saia do campo. Depois um CNPJ com dígito verificador errado.
- **Resultado esperado:** aparece "Buscando dados do CNPJ…" e depois "Dados preenchidos pela Receita (situação: ...). Confira antes de criar."; só os campos vazios são preenchidos; CNPJ inválido nem chega a consultar (400 no servidor, sem chamar a BrasilAPI); CNPJ que a Receita não conhece responde 404 e serviço fora do ar mostra "Não foi possível consultar o CNPJ...", sem travar o cadastro.
- **Cobertura:** int `CnpjTests.Cnpj_invalido_devolve_400_sem_consultar_o_servico_externo`, `Consulta_devolve_os_dados_404_quando_nao_existe_e_502_quando_o_servico_cai`, `Consulta_exige_usuario_autenticado`. **Manual:** consulta real à BrasilAPI (depende de internet).

#### AUT-35 Importar campos da Ploomes
- **Objetivo:** não recriar à mão os campos que já existem na Ploomes.
- **Passos:** Configurações > **Importar da Ploomes**. Informe a API Key e **Conectar**. Escolha uma entidade (por exemplo "Cliente"), confira os campos marcados e **Importar**. Repita a importação. Em Modelos de documento, use o botão de importar o modelo da Ploomes.
- **Resultado esperado:** os campos são criados em Configurações > Campos e formulários, com tipo, obrigatório, tamanho e fórmulas; "✓ N importados"; ao repetir, "N já existentes"; o modelo "Proposta Comercial 3.0" é criado uma vez ("Modelo já existe." depois). Só administrador.
- **Cobertura:** int `MapaPermissaoRotasTests.Importar_modelo_ploomes_so_para_administrador` (só a regra de acesso). **Manual:** depende da conta real da Ploomes (API Key) e roda no navegador; o modelo exige a pasta `HTML ploomes` no servidor (não foi coberto para não alterar o modelo padrão do banco de testes).

---

## 5. Matriz de cobertura

`●` = coberto de forma automatizada; `◐` = coberto em parte; `—` = não se aplica; `M` = manual.

| Cenário | Integração (API real) | vitest | e2e | Manual |
|---|---|---|---|---|
| AUT-01 Criar automação | ● | — | ● | M (efeito em tempo real) |
| AUT-02 Validação | ● | — | ● | — |
| AUT-03 Descartar edição | — | — | ● | — |
| AUT-04 Ativar e desativar | ● | — | ● | — |
| AUT-05 Acesso restrito | ● | — | ● | — |
| AUT-06 Blocos E/OU | ● (novo) | — | — | M (montar na tela) |
| AUT-07 Fórmula | ● | — | — | — |
| AUT-08 Editado | ● (novo) | — | ◐ | — |
| AUT-09 Etapa mudou | ● | — | — | M (atalho do funil) |
| AUT-10 Periodicamente | ● (novo) | — | — | M (horário real) |
| AUT-11 Vencido | ● | — | — | — |
| AUT-12 Etiqueta adicionada/removida | ● | — | — | — |
| AUT-13 Proposta | ● (novo) | — | — | — |
| AUT-14 Cascata e profundidade | ● (novo) | — | — | — |
| AUT-15 Tudo ou nada | ● | — | — | — |
| AUT-16 Mover, status, ganhar, perder | ● | — | ◐ | — |
| AUT-17 Tarefas e responsável | ● | — | — | — |
| AUT-18 Editar dados | ● | — | ◐ | — |
| AUT-19 Etiqueta e interação | ● | — | — | — |
| AUT-20 Webhook SSRF | ● (novo) | — | — | M (destino real) |
| AUT-21 E-mail | ● | — | — | M (caixa real) |
| AUT-22 Fila | ● (novo) | ● (novo) | — | M (tela) |
| AUT-23 Histórico | ● (novo) | — | — | M (painel) |
| AUT-24 Tipos de interação | ● | — | — | M (tela) |
| AUT-25 Etiquetas | ● | — | ● (novo) | — |
| AUT-26 RD Station | ● | ● | — | M (conta RD real) |
| AUT-27 Usuário de integração | ● (novo) | — | — | — |
| AUT-28 Chaves de API | ● | — | ● (novo) | — |
| AUT-29 Importação (assistente) | ● (novo) | — | ● (novo) | — |
| AUT-30 Importação (regras) | ● (novo) | — | — | M (10.000+ linhas) |
| AUT-31 REST hooks | ● | ● | — | M (Zapier/Make/n8n real) |
| AUT-32 Agenda .ics | ● | — | — | M (Google/Outlook) |
| AUT-33 Webhook de entrada e mesclados | ● (novo) | — | — | M (lista) |
| AUT-34 CNPJ | ● | — | — | M (BrasilAPI real) |
| AUT-35 Importar da Ploomes | ◐ | — | — | M (conta Ploomes) |

---

## 6. Lacunas e testes adicionados

### 6.1 Situação antes e depois

- **35 cenários** no roteiro.
- **Antes desta etapa:** 21 cenários tinham cobertura automatizada razoável (AUT-01 a 05, 07, 09, 11, 12, 15 a 19, 21, 24, 26, 28, 31, 32, 34), 10 tinham cobertura parcial (AUT-08, 10, 13, 14, 20, 23, 25, 27, 30, 35) e 4 não tinham nenhuma (AUT-06, 22, 29, 33).
- **Depois:** 34 cenários com cobertura automatizada razoável; só o AUT-35 continua parcial, porque depende da conta real da Ploomes. Os passos que exigem conta real ou olho humano ficam marcados como manual na matriz.

### 6.2 Testes escritos

| Arquivo | Camada | Testes | Cenários |
|---|---|---|---|
| `tests/AST.Comercial.Tests/Integracao/AceiteAutomacoesTests.cs` | integração | 10 | AUT-05, 06, 08, 10, 13, 14, 20, 22, 23 |
| `tests/AST.Comercial.Tests/Integracao/AceiteImportacaoTests.cs` | integração | 9 | AUT-29, 30 |
| `tests/AST.Comercial.Tests/Integracao/AceiteIntegracoesTests.cs` | integração | 6 | AUT-27, 32, 33 |
| `AST.Comercial.Web/src/components/admin/automacoes/__tests__/filaEnums.spec.ts` | vitest | 4 | AUT-22 |
| `AST.Comercial.Web/e2e/aceite-automacoes.e2e.ts` | e2e (**não rodado**, o integrador roda) | 3 | AUT-25, 28, 29 |

Total: **25 testes de integração, 4 de vitest e 3 e2e novos.**

Resultado das execuções desta etapa: backend completo **1.018 de 1.018** testes aprovados (993 existentes e 25 novos, 7,3 min); `vue-tsc --build` sem erros; vitest **186 de 186** (182 existentes e 4 novos). Os 3 e2e novos **não foram rodados** (o ambiente desta etapa não permite); foram escritos conferindo cada seletor no código dos componentes e o integrador precisa rodá-los e ajustar o que for preciso.

### 6.3 O que continua manual e por quê

- Conta real do **RD Station**, do **Zapier/Make/n8n**, da **Ploomes**, **Google Agenda/Outlook** e **BrasilAPI**: dependem de serviço externo; os testes usam destinos falsos.
- **Horário real** do gatilho periódico (o agendador roda a cada minuto) e o **envio real de e-mail** (SES).
- Telas sem e2e: "Automações em execução", painel de histórico, montagem de blocos E/OU, atalho do funil, Tipos de interação, lista de Integrações e aplicativos.
- Importação de arquivo com mais de 10.000 linhas e o download do relatório de erros pela tela.

### 6.4 Bugs encontrados e corrigidos

1. **Webhook de entrada das Integrações nunca processava nada** (`Controllers/IntegracoesController.cs`, ação `Callback`). A chamada é anônima, então a empresa do contexto era 0 e os filtros globais escondiam os fluxos, os mapeamentos e os registros: a resposta era sempre `processado: false`. Correção mínima: depois de achar a integração pela chave, o contexto assume a empresa dela e um nome de autor ("Integração (nome)"). Os três testes de `AceiteIntegracoesTests` que cobrem o fluxo falhavam antes e passam depois.
2. **Tela "Automações em execução" mostrava o gatilho errado** (`FilaProcessamento.vue`). A lista que decodifica o número do gatilho estava desatualizada: depois de "Etiqueta adicionada" vinha "Etiqueta removida" em vez de "Periodicamente", e faltavam "Proposta visualizada" e "Proposta vencendo". Itens de "Periodicamente" apareciam como "Etiqueta removida", "Proposta visualizada" como "Periodicamente", e assim por diante. Correção: a lista passou para `filaEnums.ts`, na ordem do servidor, com teste nos dois lados (vitest e `Numeros_dos_enums_que_a_tela_da_fila_decodifica_nao_mudam`) para o erro não voltar.

### 6.5 Divergências entre a documentação e o código

- **"Importar da Ploomes"** (descrição do menu: "Trazer os dados da conta Ploomes"; paridade 11.1: "importação CSV e da Ploomes ✅"): na prática importa **só a definição de campos**, não clientes nem negócios.
- **"Integrações e aplicativos"** (descrição: "ERP, webhooks e fluxos de integração"): a tela só **lista** as integrações. Criar integração, fluxo e mapeamento é feito pela API OData.
- **Paridade 5.1 ("Gatilhos por evento, campo alterado e periódico")**: "Campo alterado" e os operadores "Mudou para/Mudou de" não existem; o resto está entregue.
- **Vendedor padrão e a Importação:** a permissão "Importar planilhas" (geral) não é a única barreira; o perfil Vendedor também não tem a entidade "Importação" na matriz e nem vê o histórico.

---

## 7. Pendências e riscos conhecidos

- **Fila de automações e agendador dependem do processo em segundo plano.** Se o processo cair entre gravar e enviar, o **e-mail da automação pode se perder** (limite conhecido, `docs/resumo-fases.md`).
- **Formato do RD Station:** o leitor assume o JSON de conversão do RD Marketing (`{ "leads": [...] }`). Conferir com um payload real antes de ir ao ar (AUT-26, manual).
- **Webhook de entrada e `ChaveExterna`:** como o mapeamento grava o campo `id` do ERP em `ChaveExterna`, depois de uma mesclagem o cliente que ficou passa a levar a **última** chave que o ERP mandou. Se o ERP continuar com dois cadastros para o mesmo cliente, as chaves se alternam no mesmo registro (não duplica, mas a chave "principal" muda).
- **Configuração de integrações sem tela:** fluxos, mapeamentos e etapas só pela API; não há como o cliente configurar sozinho um webhook de entrada.
- **Importar da Ploomes** roda no navegador, guarda a API Key no `localStorage` e usa um servidor fixo da Ploomes (`api2-s08-public.ploomes.com`); conta em outro servidor falha. Considerar mover para o servidor.
- **"Valor único"** não tem índice no banco e o filtro de itens de campo lê até 1.000 candidatos (limites gerais do produto que afetam a importação com "Atualizar" em bases muito grandes).
- **Rate limit do RD Station** é por IP e conexão, em memória: reiniciar o servidor zera os contadores; atrás de balanceador sem `X-Forwarded-For`, todos os envios contam como um só IP.
- **REST hooks** só funcionam para quem vê a entidade com escopo "Todos".
- **Ações em breve** (Notificar usuário, Criar contato/proposta/negócio, Gerar documento) e **WhatsApp e cadência** (paridade 5.5) não existem.
- **Sandbox** (paridade 11.6): não existe ambiente de testes isolado; os testes de aceite devem usar marcas únicas nos títulos para não disparar regras reais.
