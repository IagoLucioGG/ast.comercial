# Aceite: Segurança e Administração

Documento de entrega e roteiro de aceite da área **Segurança e Administração** do AST Comercial. Prefixo dos cenários: `ADM`.
Escrito a partir do código do commit `d7f573f` (branch `wt/conta`), conferido contra `docs/resumo-fases.md` e `docs/paridade-configuracao-ploomes.md`.

## 1. Visão geral

Esta área cuida de quem entra no sistema e do que cada pessoa pode fazer. Reúne o login e a sessão, a política de senha e a verificação em duas etapas (MFA), os perfis com a matriz de permissões, os módulos do sistema, os usuários e as equipes, os dados e a aparência da empresa, o acesso temporário do suporte, a auditoria e a configuração do assistente Ast. A regra de ouro vale em tudo: **o servidor decide**. A tela só esconde o que o servidor recusaria. Se alguém abrir uma URL ou chamar a API na mão, recebe `403` com a mensagem do motivo.

## 2. O que foi entregue

Legenda de permissão: **Admin** = perfil Administrador; **Todos** = qualquer usuário logado.

### 2.1 Login e sessão

| Funcionalidade | Onde fica | Quem usa | Regras do servidor, padrões e limites |
|---|---|---|---|
| Login com e-mail e senha | Tela de login (`/login`) | Todos | Resposta com token de acesso e `refreshToken`. Senha errada e e-mail desconhecido recebem a mesma mensagem, "Credenciais inválidas.", e uma espera de 200 a 500 ms (dificulta tentativa em massa). E-mail ou senha vazios: `400`. Usuário inativo não entra. |
| Token de acesso e renovação | Automática | Todos | Token de acesso vale **60 minutos**. O `refreshToken` vale **7 dias** e é **de uso único**: ao renovar, o antigo é revogado e vem um novo par. Refresh vencido, desconhecido ou revogado: `401`. Refresh vazio: `400`. A tela renova sozinha ao receber `401` e repete a chamada; se não conseguir, encerra a sessão e volta ao login (`api.ts`). |
| Logout | Menu do usuário (cabeçalho) | Todos | Revoga **só a sessão atual** (pelo refresh token enviado ou pelo token da requisição). As outras sessões do mesmo usuário continuam. Não revoga o refresh token de outra pessoa. |
| Sessão restrita | Tela "Antes de continuar" | Todos | Com senha vencida ou MFA exigido e ainda não configurado, o login funciona, mas o token traz uma restrição. O servidor recusa tudo (`403` com `codigo`), exceto trocar a senha ou configurar o MFA. |

### 2.2 Segurança (política de senha e MFA)

Item da paridade: **6.4** (senha) e **6.5** (MFA).

| Funcionalidade | Onde fica | Quem usa | Regras do servidor, padrões e limites |
|---|---|---|---|
| Política de senha | Configurações > Usuários > **Segurança** > "Política de senha" | Admin | Tamanho mínimo (padrão **8**, aceita 6 a 100). Exigir maiúscula, minúscula, número e símbolo (padrão: nenhuma exigida). Validade em dias (padrão **0 = não expira**, máximo 3650). Aviso antes de vencer (padrão **7** dias, de 0 a 365, sempre menor que a validade). Não repetir as últimas N senhas (padrão **0**, máximo 24). Vale ao criar usuário, trocar e redefinir senha. Senhas atuais seguem valendo até a próxima troca. |
| Mensagem da política | Em qualquer troca de senha | Todos | O servidor diz o que falta: "A senha precisa ter ao menos 8 caracteres, uma letra maiúscula…". Repetida: "Essa senha já foi usada. Escolha uma diferente das últimas N senhas." Só o hash entra no histórico. |
| Aviso de vencimento | Faixa no topo "Sua senha vence em N dias" com o link **Trocar senha**, e aviso ao entrar | Todos | Aparece dentro do prazo de aviso. Fechada, volta no próximo login. |
| Senha vencida | Tela "Antes de continuar" | Todos | A pessoa entra, mas o servidor só aceita a troca de senha até ela concluir. Depois renova o token e a restrição some. |
| Minha conta | Menu do usuário > **Minha conta** (`/minha-conta`) | Todos | Trocar a própria senha (pede a senha atual) e gerir o MFA. Também mostra "Sua senha vale até DD/MM/AAAA" quando a empresa expira senhas. Usuário de integração não tem senha nem MFA. |
| MFA por aplicativo (TOTP) | Minha conta > "Verificação em duas etapas" > **Ativar** | Todos | Mostra QR code e a chave em grupos de 4 (e um link `otpauth://`). Só ativa depois de um código correto de 6 dígitos. O segredo fica cifrado (Data Protection). O MFA **não** se liga por `PATCH` no usuário. |
| Login com MFA | Tela de login, passo "Código de verificação" | Todos | Depois da senha, o servidor devolve um desafio (vale **5 minutos**) e nenhum token. O token só sai com o código correto. Código usado não vale duas vezes; tolerância de 1 intervalo para cada lado. Desafio adulterado ou vencido: `401` "A etapa de login expirou. Entre novamente." |
| Códigos de recuperação | Mostrados ao ativar; "Gerar novos códigos" | Todos | **10 códigos**, cada um vale uma vez e entra no lugar do código do aplicativo. Gerar novos exige a senha e invalida os antigos. Mostrados uma só vez (botões Copiar e Baixar). |
| Bloqueio por tentativas | Login com MFA | Todos | **5** códigos errados bloqueiam o MFA do usuário por **15 minutos** (`429`, "Muitas tentativas. Tente novamente em N min."). O contador zera com um acerto. |
| Desativar o MFA | Minha conta > **Desativar** | Todos | Pede a senha ou um código. Apaga os códigos de recuperação. Com "Exigir de todos" ligado, o servidor recusa. |
| Exigir de todos | Segurança > "Verificação em duas etapas" > **Exigir de todos os usuários** | Admin | Quem ainda não usa o aplicativo cai na tela "Antes de continuar" no próximo login e só sai dela depois de ativar. Desligado (padrão), a sessão não é restringida. |
| Admin redefine senha e MFA | Tabela de usuários, ícones **Redefinir senha** e **Redefinir verificação em duas etapas** | Admin | A redefinição respeita a política e o histórico. Revoga os refresh tokens do usuário. Redefinir MFA apaga segredo e códigos. Só o admin da própria empresa. |

### 2.3 Perfis e permissões

Itens da paridade: **3.3**, **3.5**, **3.6**, **3.9**, **6.7**, **10.2**.

| Funcionalidade | Onde fica | Quem usa | Regras do servidor, padrões e limites |
|---|---|---|---|
| Perfis | Configurações > Usuários > **Perfis de usuário** | Admin | Quatro perfis padrão: **Administrador**, **Gestor comercial**, **Vendedor**, **Visualizador**. Botões **Novo** (começa com as permissões de Vendedor), **Duplicar**, **Renomear** e **Excluir**. Nome único ("Já existe um perfil com esse nome."). O Administrador não se restringe nem se exclui. Excluir perfil com usuários exige escolher o perfil que recebe. Duplicar leva as permissões, as gerais, os módulos e a opção de escopo de equipe. |
| Matriz por entidade | Mesma tela, tabela de permissões | Admin | Colunas **Ver, Criar, Editar, Excluir** e os escopos **Ver quais, Editar quais, Excluir quais**: **Todos**, **Da equipe**, **Próprios** (pelo responsável). "Nenhum" é a ação desmarcada. O escopo de editar e excluir **não pode ser mais amplo** que o de ver (a tela desabilita, o servidor recusa com `422`). Salva com **Salvar permissões** e vale na hora. Tirar "Ver" bloqueia a entidade inteira ("Sem permissão para ver…", `403`). |
| Ações do negócio | Linha "Ações do negócio" do Negócio | Admin | **Ganhar e perder**, **Reabrir ganhos e perdidos**, **Remanejar para outro funil**. Padrão: Vendedor ganha, perde e remaneja, mas não reabre; Gestor e Administrador reabrem. |
| Mesclar | Linha "Duplicados" (Cliente, Contato, Negócio) | Admin | **Mesclar registros duplicados**, por entidade. Exige poder editar os dois registros. |
| Permissões gerais | Bloco "Permissões gerais" do perfil (salvam ao clicar) | Admin | **Exportar grades**, **Importar planilhas**, **Ver atividades de todos** (desligada, o escopo de atividades não passa de "Da equipe"), **Configurar marcadores (etiquetas)**, **Criar abas e alterar colunas das grades**. Padrão: todas ligadas. O servidor recusa exportar, importar, criar etiqueta ou aba sem a permissão. O Administrador tem todas, sempre. |
| Escopo de equipe ampliado | Bloco "Clientes e contatos" > **Incluir clientes e contatos de negócios da equipe** | Admin | Com escopo "Da equipe" ou "Próprios", o perfil também vê clientes e contatos ligados a negócios cujo responsável ou colaborador está no escopo. Padrão: desligada. |
| Módulos por perfil | Bloco "Módulos" do perfil | Admin | Atividades, Propostas, Pedidos, Produtos, Metas, Relatórios, Aprovações e Ast. Desligado no perfil: some do menu e o servidor responde `403` para aquele perfil. Padrão: todos ligados. Administrador não tem módulo desligado. |
| Módulos da empresa | Configurações > Geral > **Módulos do sistema** | Admin | Vale para **todos, inclusive o Administrador**. Os dados continuam guardados. Pedidos fica desligado quando as vendas são integradas a um ERP (Dados da empresa). O `PATCH` da empresa não altera módulos. |
| Colaboradores | Aba de colaboradores no negócio e no cliente | Quem pode editar o registro | Colaborador passa a ver e editar o registro mesmo fora do escopo. Contatos seguem os colaboradores do cliente. |
| Abas (visões) compartilhadas | Grades (Negócios, Clientes…) | Quem tem "Criar abas e alterar colunas" | Compartilha com usuários e equipes. A opção "só eu posso alterar" trava edição e exclusão dos demais. A aba de outra empresa nunca aparece. |
| Vendedor sem Configurações | Menu e rotas `/admin/*` | Vendedor | O item **Configurações** não aparece. Abrir `/admin/...` pela URL volta ao resumo com o aviso "Sem permissão". O servidor recusa as APIs de administração com `403`. |

### 2.4 Usuários e equipes

Itens da paridade: **3.1**, **3.10**, **11.1** (parte de administração).

| Funcionalidade | Onde fica | Quem usa | Regras do servidor, padrões e limites |
|---|---|---|---|
| Tabela de usuários | Configurações > Usuários > **Tabela de usuários** | Admin | Busca por nome ou e-mail, filtro **Ativos / Inativos / Todos**, coluna "2 etapas". Mostra os 100 primeiros; use a busca para o resto. |
| Criar usuário | Botão **Novo usuário** | Admin | Nome (até 150) e e-mail únicos e válidos, perfil, cargo, departamento, URL da foto (http, https ou `/`) e senha inicial dentro da política (botão **Gerar**). A senha nunca volta em nenhuma resposta da API. |
| Inativar e reativar | Ícone **Desativar** / **Ativar** na linha | Admin | Inativo perde o acesso **na hora** (token e login) e sai das listas de seleção. Continua na lista de inativos e pode ser reativado. O último administrador ativo não pode ser desativado ("A empresa precisa ter ao menos um administrador ativo."). |
| Transferir carteira | Janela "Desativar usuário" > "Transferir a carteira" | Admin | Escolhe o que passa (clientes, negócios e atividades em andamento, propostas aguardando) e **Quem recebe**. Só o que está aberto é movido. Destino inválido recusa e não muda nada. |
| Equipes | Configurações > Usuários > **Equipes de usuários** | Admin | Nome único (até 150), descrição, membros com papel **Membro** ou **Responsável (líder)**. O responsável é só uma identificação (coluna "Responsável"); **não dá permissão extra**. Usuário de integração não entra em equipe. Já é membro: recusa. Excluir a equipe desfaz os vínculos e os usuários continuam ativos. O escopo "Da equipe" vale para todos os membros ativos da equipe. |
| Usuários de integração | Configurações > Integrações > **Usuários de integração** | Admin | Sem senha e sem MFA. A chave (`X-Api-Key`) só aparece ao criar ou ao **Regenerar**; regenerar invalida a anterior na hora. Inativo, a chave para de valer. Opção de deduplicar cliente e contato na criação. Chaves de API e RD Station ficam na área de integrações. |

### 2.5 Conta

Itens da paridade: **6.2**, **6.3**, **3.12**, **6.9**, **white label (Fase 3)**.

| Funcionalidade | Onde fica | Quem usa | Regras do servidor, padrões e limites |
|---|---|---|---|
| Dados da empresa | Configurações > Geral > **Dados da empresa** | Admin edita, os demais leem | Nome (obrigatório, até 200), razão social, CNPJ, e-mail (válido), telefone, endereço, cidade, estado, URL da logo nos documentos (`http`, `https` ou `/`). Vendedor e outra empresa não alteram. Opção de vendas integradas a um ERP. |
| Fuso horário | Mesma tela, bloco "Fuso horário" | Admin | Padrão **America/Sao_Paulo**. Lista com o Brasil e outros. Aceita o id do Windows e grava o id IANA. Vale para fórmulas de data e hora, documentos, e-mails de proposta, Ast e automações "Periodicamente" (que passam a rodar no mesmo horário do novo relógio). |
| Idioma e região | Mesma tela, bloco "Idioma e região" | Admin | **pt-BR, en-US ou es** para números, moeda e datas na tela e nos documentos. País da conta define a máscara do telefone e o DDI do WhatsApp. Os textos do sistema continuam em português. Valor inválido: `422`. |
| Aparência | Configurações > Geral > **Aparência** | Admin altera, todos leem | Nome exibido (padrão "AST Comercial"), logo (PNG, JPG ou SVG, até 512 KB), favicon (até 128 KB), cor principal e de destaque (`#RRGGBB`). SVG com script é recusado. Avisa quando o contraste é ruim. Vale para menu, aba do navegador, páginas públicas (proposta e formulários externos) e e-mails. **A tela de login não muda**. |
| Acesso do suporte | Configurações > Usuários > **Acesso do suporte** | Admin | Política **Pedir liberação** (padrão) ou **Permitir acesso do suporte** (4 h, somente leitura, sem pedido). Liberar: de 1 a 72 horas, modo Somente leitura ou Leitura e escrita, motivo de 5 a 300 caracteres. Uma liberação vigente por vez. **Revogar agora** encerra a sessão do suporte. O servidor aplica o somente leitura. Tudo fica no "Registro de acessos do suporte". A entrada é em `/suporte/entrar`, com a chave da plataforma. |
| E-mails enviados | Configurações > Geral > **E-mails enviados** | Admin | Cópia oculta (Cco) de propostas, avisos de aprovação e e-mails de automação. O registro guarda destinatário, assunto, data, origem (Proposta, Automação, Aprovação, Outro) e situação (Enviado, Falhou). **Não guarda corpo nem anexo.** |
| Registro de alterações (auditoria) | Aba **Histórico** do cliente e do negócio; `odata/RegistrosAlteracao`; registro do suporte | Quem vê o registro; Admin vê tudo | Toda criação, edição e exclusão grava quem, quando, o que mudou e os valores antes e depois. **Nunca grava** senha, hash, token, chave de API nem segredo do MFA. Isolado por empresa. Dado pessoal (LGPD) sai mascarado para quem não é admin. Atenção: o item de menu "Registro de alterações" mostra hoje a lista de atividades (ver seção 7). |
| Automações em execução | Configurações > Geral > **Automações em execução** | Admin | Só referência aqui. Fila de processamento: status Pendente, Em execução, Concluído, Falha, Falha definitiva e Cancelado, com tentativas e próxima tentativa. Atualiza sozinha. O comportamento das automações é aceito na área de Automações. |

### 2.6 Ast (assistente de IA)

| Funcionalidade | Onde fica | Quem usa | Regras do servidor, padrões e limites |
|---|---|---|---|
| Ast não configurado | Barra do cabeçalho: campo "Ast não configurado" (com o link **Configurar** para o admin); painel do Ast | Todos veem; só o admin configura | Empresa nova nasce desligada e sem chave. `GET /api/ast/status` devolve `habilitado` e `configurado`. Perguntar sem configuração: "O Ast ainda não está configurado…". |
| Configuração | Configurações > Geral > **Ast (IA)** | Admin | Provedor, URL da API (só `https`; `http` apenas para servidor local), modelo, chave, limite de tokens por resposta (100 a 8000), **Ast ligado nesta empresa**, **Testar conexão**, **Remover chave**. Ligar sem chave é recusado ("Informe a chave da API para habilitar o Ast."). A chave fica só no servidor: não volta para a tela e não entra na auditoria. |
| Ast desligado | Painel do Ast | Todos | Configurado mas desligado: "O Ast está desligado nesta empresa…". Ele só consulta e sempre dentro do que o usuário pode ver. |
| Módulo Ast | Módulos do sistema e módulos do perfil | Admin | Módulo desligado (empresa ou perfil): some do menu e as rotas `/api/ast/*` respondem `403` para quem não o tem. |

## 3. Configuração necessária em produção

| Chave (`appsettings`) | Para quê | Observação |
|---|---|---|
| `Jwt:Chave`, `Jwt:Emissor`, `Jwt:Audiencia` | Assinatura dos tokens | O `appsettings.json` do repositório traz uma chave de exemplo. **Troque por um segredo próprio** (mínimo 32 caracteres) antes de publicar. |
| `DataProtection:Pasta` | Cifra do segredo do MFA e de outros segredos | Pasta persistente. Sem ela, o MFA de todos se perde a cada publicação. |
| `Suporte:ChavePlataforma` | Entrada do suporte | Mínimo 24 caracteres. Sem a chave, ninguém entra como suporte. |
| `Arquivos:Pasta` | Armazena logo e favicon da empresa | Persistente, com backup. |
| `App:UrlPublica` | Logo e links nos e-mails e nas páginas públicas | URL pública do sistema. |
| `Email:Smtp` | E-mails de proposta, aprovação e automação (e a cópia oculta) | Amazon SES ou outro SMTP. |
| Balanceador | IP real no registro de acessos e no limite de taxa | Encaminhar os cabeçalhos `X-Forwarded-*`. |

O Ast não usa `appsettings`: provedor, modelo e chave ficam na tela, por empresa. Conta real do provedor de IA é necessária só para o teste ADM-35 passo final.

## 4. Roteiro de aceite do cliente

Logins: admin `admin@astcomercial.com` / `admin123`; vendedores `carlos@`, `wania@`, `rafael@`, `juliana@astcomercial.com` / `Demo@2026!`.
Dica: nos cenários que mexem na política da empresa (ADM-05 a ADM-08, ADM-13), volte o valor original ao final para não atrapalhar os demais.
Siglas da cobertura: **Integração** = `tests/AST.Comercial.Tests/Integracao`, **Unitário** = `tests/AST.Comercial.Tests/Autorizacao`, **Vitest** = `AST.Comercial.Web/src/**/__tests__`, **E2E** = `AST.Comercial.Web/e2e`. "Novo" marca o que foi escrito nesta tarefa.

### 4.1 Login e sessão

#### ADM-01 Entrar com e-mail e senha corretos
- **Objetivo:** confirmar que um usuário ativo entra e vê o menu do seu perfil.
- **Pré-condições:** vendedor `carlos@astcomercial.com`.
- **Passos:** 1. Abra `/login`. 2. Em **Email** digite `carlos@astcomercial.com`; em **Senha** `Demo@2026!`. 3. Clique em **Entrar**.
- **Resultado esperado:** abre o resumo com o menu lateral "Menu principal". O item **Configurações** não aparece.
- **Cobertura automatizada:** E2E `login.e2e.ts` "com sessão, entra e vê o menu"; Integração `SegurancaAcessoTests.Usuarios_de_demonstracao_continuam_entrando_como_antes`.

#### ADM-02 Senha errada ou campos vazios
- **Objetivo:** confirmar que o login recusa sem revelar se o e-mail existe.
- **Pré-condições:** nenhuma.
- **Passos:** 1. Em `/login`, clique em **Entrar** com os campos vazios. 2. Digite `carlos@astcomercial.com` com a senha `errada` e clique em **Entrar**. 3. Repita com `naoexiste@teste.com` e qualquer senha.
- **Resultado esperado:** campos vazios pedem o preenchimento. Nos passos 2 e 3 aparece a mesma mensagem, "Credenciais inválidas", e a tela continua no login.
- **Cobertura automatizada:** E2E `login.e2e.ts` "senha errada mostra o erro e continua no login" e "campos vazios pedem preenchimento"; Integração `AutenticacaoIsolamentoTests.Senha_errada_da_401`, `AceiteAdministracaoTests.Login_sem_email_ou_sem_senha_da_400_e_usuario_desconhecido_recebe_a_mesma_mensagem_da_senha_errada` (novo).

#### ADM-03 Renovação do token e sessão expirada
- **Objetivo:** confirmar que a sessão se renova sozinha e que, sem renovação possível, o sistema volta ao login.
- **Pré-condições:** nenhuma para o passo 1. Para o passo 2, acesso às ferramentas do navegador (F12).
- **Passos:** 1. Abra `/negocios` sem estar logado. 2. Entre como vendedor. No navegador, troque o valor de `token` por `x` (Application > Local Storage) e recarregue a página `/negocios`. 3. Troque também o valor de `refreshToken` por `x` e recarregue.
- **Resultado esperado:** passo 1 leva ao login. Passo 2: a tela renova a sessão sozinha e mostra os negócios, sem pedir senha. Passo 3: sem como renovar, volta ao login. No servidor, o refresh token só vale uma vez e vence em 7 dias; token de acesso vencido responde `401`.
- **Cobertura automatizada:** E2E `login.e2e.ts` "sem sessão, qualquer tela leva ao login"; Vitest `services/__tests__/api.spec.ts` "401 renova o token e repete a requisição" e "401 sem conseguir renovar encerra a sessão"; Integração `AceiteAdministracaoTests.Renovar_o_token_troca_o_refresh_e_o_refresh_antigo_deixa_de_valer`, `Refresh_vencido_desconhecido_ou_vazio_e_recusado`, `Token_de_acesso_vencido_e_recusado_com_401` (todos novos). Os passos 2 e 3 pelas ferramentas do navegador são **manuais**.

#### ADM-04 Sair encerra só a sessão atual
- **Objetivo:** confirmar que o logout não derruba as outras sessões do mesmo usuário.
- **Pré-condições:** o mesmo usuário logado em dois navegadores (A e B).
- **Passos:** 1. No navegador A, abra o menu do usuário e clique em **Sair**. 2. No navegador B, navegue para outra tela e recarregue.
- **Resultado esperado:** A volta ao login e não consegue renovar a sessão. B continua logado.
- **Cobertura automatizada:** Integração `PendenciasTecnicasLote3Tests.Logout_com_o_refresh_token_revoga_so_aquela_sessao`, `Logout_sem_corpo_revoga_a_sessao_do_token_enviado`, `Logout_nao_revoga_refresh_token_de_outro_usuario`. A conferência pelos dois navegadores é **manual**.

### 4.2 Segurança

#### ADM-05 Política de senha: tamanho e tipos de caractere
- **Objetivo:** confirmar que a empresa define a força mínima da senha e o servidor aplica.
- **Pré-condições:** admin.
- **Passos:** 1. Vá em **Configurações > Usuários > Segurança**. 2. Em "Política de senha", deixe **Tamanho mínimo** em 10 e marque **Letra maiúscula** e **Número**. 3. Clique em **Salvar**. 4. Em **Tabela de usuários**, clique em **Novo usuário**, preencha nome e e-mail e digite a senha `curta1`. 5. Clique em **Salvar**. 6. Troque a senha por `SenhaForte123` e salve.
- **Resultado esperado:** passo 3: "Política de segurança salva." Passo 5: recusa com a lista do que falta (por exemplo, "A senha precisa ter ao menos 10 caracteres, uma letra maiúscula…"). Passo 6: cria o usuário. Tamanho fora de 6 a 100 é recusado ("Entre 6 e 100.").
- **Cobertura automatizada:** Integração `SegurancaAcessoTests.Politica_e_aplicada_ao_criar_usuario_e_a_mensagem_diz_o_que_falta`, `Minuscula_obrigatoria_e_recusada_quando_falta`, `Troca_e_redefinicao_de_senha_seguem_a_politica`, `Configuracao_invalida_da_politica_e_recusada`, `Usuario_comum_nao_altera_a_politica_da_empresa`, `Padrao_da_empresa_mantem_o_comportamento_anterior`; Unitário `TotpEPoliticaSenhaTests.Politica_padrao_so_exige_o_tamanho_minimo`, `Mensagem_lista_exatamente_o_que_falta`; Vitest `composables/__tests__/seguranca.spec.ts`. A tela **Segurança** em si é **manual**.

#### ADM-06 Histórico: não repetir as últimas senhas
- **Objetivo:** confirmar que senhas recentes não voltam.
- **Pré-condições:** admin; usuário de teste com senha conhecida.
- **Passos:** 1. Em **Segurança**, ponha **Não repetir as últimas** em 3 e salve. 2. Entre com o usuário de teste, abra **Minha conta** e troque a senha para `Nova1@2026a`. 3. Tente trocar de volta para a senha anterior.
- **Resultado esperado:** o passo 3 é recusado: "Essa senha já foi usada. Escolha uma diferente das últimas 3 senhas." Vale também para **Redefinir senha** feita pelo admin. Com 0, pode repetir.
- **Cobertura automatizada:** Integração `SegurancaAcessoTests.Historico_impede_repetir_as_ultimas_senhas_e_guarda_so_hash`.

#### ADM-07 Validade da senha e aviso de vencimento
- **Objetivo:** confirmar o aviso "Sua senha vence em N dias".
- **Pré-condições:** admin; usuário cuja senha foi criada há pouco.
- **Passos:** 1. Em **Segurança**, ponha **Validade da senha (dias)** em 30 e **Avisar antes (dias)** em 30 (a tela recusa: o aviso precisa ser menor que a validade). 2. Corrija **Avisar antes** para 29 e salve. 3. Entre com o usuário de teste.
- **Resultado esperado:** passo 1: "Precisa ser menor que a validade." Passo 3: aviso ao entrar e faixa "Sua senha vence em 29 dias." com o link **Trocar senha**; a faixa fechada só volta no próximo login. Em **Minha conta** aparece "Sua senha vale até …". Com validade 0, a senha antiga continua valendo e não há aviso.
- **Cobertura automatizada:** Integração `SegurancaAcessoTests.Senha_a_vencer_avisa_os_dias_restantes`, `Sem_expiracao_a_senha_antiga_continua_valendo`; Unitário `TotpEPoliticaSenhaTests.Vencimento_e_aviso_contam_em_dias`. A faixa e o aviso na tela são **manuais** (dependem de a senha estar perto do vencimento).

#### ADM-08 Senha vencida: só a troca de senha é aceita
- **Objetivo:** confirmar que senha vencida não trava o login, mas trava o resto.
- **Pré-condições:** usuário com senha vencida (admin define validade de 1 dia e o usuário fica 1 dia sem trocar, ou o time técnico antecipa a data no banco).
- **Passos:** 1. Entre com o usuário. 2. Tente abrir `/negocios` pela barra de endereço.
- **Resultado esperado:** o login funciona e abre a tela **Antes de continuar** com "Sua senha venceu. Crie uma senha nova para continuar." Qualquer outra tela volta para ela, e o servidor recusa as APIs (`403`). Depois de **Trocar senha**, o sistema libera o acesso.
- **Cobertura automatizada:** Integração `SegurancaAcessoTests.Senha_vencida_entra_mas_o_servidor_recusa_tudo_ate_trocar`. A tela é **manual** (exige senha realmente vencida).

#### ADM-09 Minha conta: trocar a própria senha
- **Objetivo:** confirmar que o usuário troca a senha e que a senha atual é exigida.
- **Pré-condições:** vendedor logado.
- **Passos:** 1. Menu do usuário > **Minha conta**. 2. Em "Senha", digite uma **Senha atual** errada, a **Nova senha** e a confirmação, e clique em **Trocar senha**. 3. Repita com a senha atual correta.
- **Resultado esperado:** passo 2 recusa. Passo 3: "Senha alterada." e o próximo login só vale com a senha nova. Confirmação diferente da nova: "A confirmação não confere com a nova senha."
- **Cobertura automatizada:** Integração `AdministracaoTests.Troca_de_senha_exige_a_senha_atual`, `SegurancaAcessoTests.Troca_e_redefinicao_de_senha_seguem_a_politica`. A tela **Minha conta** é **manual**.

#### ADM-10 Ativar e desativar a verificação em duas etapas (QR code)
- **Objetivo:** confirmar a ativação com aplicativo autenticador e a desativação.
- **Pré-condições:** vendedor logado; celular com Google Authenticator, Microsoft Authenticator ou Authy.
- **Passos:** 1. **Minha conta** > "Verificação em duas etapas" > **Ativar**. 2. Leia o QR code no aplicativo (ou digite a chave). 3. Digite um código errado e clique em **Confirmar**. 4. Digite o código correto e clique em **Confirmar**. 5. Guarde os códigos de recuperação (**Copiar** ou **Baixar**) e clique em **Guardei os códigos**. 6. Clique em **Desativar**, informe a senha e confirme.
- **Resultado esperado:** passo 3: "Código inválido. Confira o código no aplicativo e o horário do celular." Passo 4: "Verificação em duas etapas ativada." e os 10 códigos são mostrados uma única vez. Passo 6: "Verificação em duas etapas desativada." e os códigos deixam de valer. Na **Tabela de usuários**, a coluna "2 etapas" mostra "Ativa" enquanto estiver ligada.
- **Cobertura automatizada:** Integração `PendenciasTecnicasLote3Tests.Configurar_mfa_devolve_o_qr_code_do_link_para_o_proprio_usuario`, `SegurancaAcessoTests.Ativar_exige_codigo_valido_e_o_segredo_fica_cifrado`, `Mfa_nao_se_ativa_por_patch_no_usuario`, `Desativar_pede_senha_ou_codigo`, `Desativar_com_a_senha_funciona_e_apaga_os_codigos`; Unitário `TotpEPoliticaSenhaTests` (vetores RFC 6238, Base32, `otpauth`). **Manual** a leitura do QR com o aplicativo real.

#### ADM-11 Login com o código do aplicativo
- **Objetivo:** confirmar que o token só sai depois do código correto.
- **Pré-condições:** usuário com a verificação ativa (ADM-10).
- **Passos:** 1. Em `/login`, informe e-mail e senha e clique em **Entrar**. 2. Na tela "Código de verificação", digite um código errado e clique em **Verificar**. 3. Digite o código atual do aplicativo e clique em **Verificar**. 4. Saia e tente o mesmo código de novo.
- **Resultado esperado:** passo 2: "Código inválido." Passo 3: entra. Passo 4: o código já usado não vale. Se a tela ficar parada mais de 5 minutos: "A etapa de login expirou. Entre novamente."
- **Cobertura automatizada:** Integração `SegurancaAcessoTests.Login_com_mfa_so_emite_token_depois_do_codigo_correto`, `Codigo_ja_usado_nao_vale_duas_vezes`, `Codigo_fora_da_tolerancia_e_recusado`, `Desafio_invalido_ou_adulterado_e_recusado`. **Manual** com aplicativo real.

#### ADM-12 Códigos de recuperação e bloqueio por tentativas
- **Objetivo:** confirmar a saída sem o celular e o bloqueio contra tentativas em massa.
- **Pré-condições:** usuário com verificação ativa e os códigos guardados.
- **Passos:** 1. No login, na etapa do código, digite um código de recuperação. 2. Tente o mesmo código de novo em outro login. 3. Em **Minha conta**, clique em **Gerar novos códigos**, informe a senha e **Gerar códigos**. 4. Erre o código 5 vezes seguidas.
- **Resultado esperado:** passo 1 entra. Passo 2 recusa (cada código vale uma vez). Passo 3: os códigos antigos deixam de valer e vêm 10 novos. Passo 4: "Muitas tentativas. Tente novamente em N min." (até 15 minutos), mesmo com o código certo depois.
- **Cobertura automatizada:** Integração `SegurancaAcessoTests.Codigo_de_recuperacao_vale_uma_vez_so`, `Novos_codigos_de_recuperacao_invalidam_os_antigos`, `Tentativas_erradas_bloqueiam_temporariamente_ate_com_o_codigo_certo`.

#### ADM-13 Exigir de todos os usuários
- **Objetivo:** confirmar que a empresa pode tornar a verificação obrigatória.
- **Pré-condições:** admin; vendedor sem MFA.
- **Passos:** 1. **Configurações > Segurança**, marque **Exigir de todos os usuários** e **Salvar**. 2. Entre como o vendedor. 3. Configure e confirme o aplicativo (como em ADM-10) e clique em **Guardei, continuar**. 4. Em **Minha conta**, procure o botão **Desativar**.
- **Resultado esperado:** passo 2 leva à tela **Antes de continuar**: "Sua empresa exige a verificação em duas etapas. Configure o aplicativo autenticador para continuar." Outras telas são recusadas até configurar. Passo 4: o botão **Desativar** não aparece, e o servidor recusa ("Sua empresa exige a verificação em duas etapas. Peça a um administrador para mudar a política."). Desmarque a opção ao final.
- **Cobertura automatizada:** Integração `SegurancaAcessoTests.Mfa_obrigatorio_leva_o_usuario_a_configurar_antes_de_usar_o_sistema`, `Mfa_opcional_por_padrao_nao_restringe_a_sessao`. **Manual** a tela com aplicativo real.

#### ADM-14 Administrador redefine senha e verificação de um usuário
- **Objetivo:** confirmar a saída para quem esqueceu a senha ou perdeu o celular.
- **Pré-condições:** admin; usuário com verificação ativa.
- **Passos:** 1. **Tabela de usuários**, ícone **Redefinir senha** na linha do usuário. 2. Use **Gerar** (ou digite) uma senha e clique em **Redefinir**. 3. Ícone **Redefinir verificação em duas etapas** e **Redefinir**. 4. O usuário tenta entrar com a senha antiga e depois com a nova.
- **Resultado esperado:** "Senha redefinida. As sessões abertas desse usuário foram encerradas." e "Verificação em duas etapas redefinida…". A senha antiga não entra; a nova entra, sem pedir código (ou, se a empresa exige, pedindo para configurar de novo). O refresh token do usuário deixa de valer. O vendedor não vê nem chama essas ações (`403`). Admin de outra empresa não alcança o usuário.
- **Cobertura automatizada:** Integração `SegurancaAcessoTests.Admin_redefine_o_mfa_do_usuario`, `So_administrador_redefine_o_mfa`, `Admin_nao_redefine_o_mfa_de_usuario_de_outra_empresa`, `AceiteAdministracaoTests.Admin_redefine_a_senha_e_o_refresh_das_sessoes_abertas_deixa_de_valer` (novo); Unitário `MapaPermissaoRotasTests.Redefinir_mfa_e_so_do_administrador_e_o_proprio_mfa_e_livre`. Atenção ao limite descrito na seção 7: o token de acesso já emitido vale até 60 minutos.

### 4.3 Perfis e permissões

#### ADM-15 Criar, duplicar, renomear e excluir perfil
- **Objetivo:** confirmar a gestão de perfis personalizados.
- **Pré-condições:** admin.
- **Passos:** 1. **Configurações > Usuários > Perfis de usuário**. 2. Selecione **Vendedor** e clique em **Duplicar**; confirme o nome sugerido e **Salvar**. 3. Clique em **Renomear**, troque o nome e **Salvar**. 4. Tente renomear usando o nome de outro perfil. 5. Atribua o perfil novo a um usuário. 6. Clique em **Excluir** no perfil novo. 7. Escolha o perfil que recebe os usuários e confirme. 8. Selecione **Administrador**.
- **Resultado esperado:** passo 2: "Perfil duplicado." com as mesmas permissões. Passo 3: "Perfil atualizado." Passo 4: "Já existe um perfil com esse nome." Passo 6: a janela diz que o perfil tem usuários e exige **Transferir para**; sem escolher, "Escolha o perfil que vai receber os usuários." Passo 7: "Perfil excluído." e o usuário passa ao perfil escolhido. Passo 8: o botão **Excluir** não existe e as permissões ficam travadas ("Acesso total").
- **Cobertura automatizada:** E2E `aceite-administracao.e2e.ts` "ADM-15" (novo, duplicar, renomear e excluir sem usuários) e `configuracoes.e2e.ts` "cria um perfil e muda a permissão de excluir negócios"; Integração `AdministracaoTests.Perfil_com_nome_repetido_e_recusado`, `Excluir_perfil_com_usuarios_exige_transferir`, `Perfil_administrador_nao_pode_ser_restringido_nem_excluido`, `ContaEUsuariosTests` (copiar leva gerais), `ModulosEEscopoEquipeTests.Copiar_perfil_leva_os_modulos_e_a_opcao_de_escopo`, `AceiteAdministracaoTests.Renomear_perfil_muda_nome_e_descricao_e_o_nome_continua_unico` (novo); Vitest `components/admin/permissoes/__tests__/permissoesApi.spec.ts` (novo). A transferência pela tela fica **manual**.

#### ADM-16 Escopo por ação: ver, editar e excluir
- **Objetivo:** confirmar que cada ação tem o seu escopo e que o servidor o aplica.
- **Pré-condições:** admin; perfil novo (de ADM-15) com um usuário; negócios de outros vendedores existentes.
- **Passos:** 1. No perfil novo, na linha **Negócios**, ponha **Ver quais** = **Todos**, **Editar quais** = **Próprios**, marque **Excluir** e ponha **Excluir quais** = **Próprios**. 2. **Salvar permissões**. 3. Entre com o usuário do perfil. 4. Abra um negócio de outra pessoa e tente alterar o título. 5. Altere e exclua um negócio dele. 6. Volte ao perfil e tente pôr **Editar quais** = **Todos** com **Ver quais** = **Próprios**.
- **Resultado esperado:** passo 3 lista todos os negócios. Passo 4: recusado (`403`). Passo 5: funciona só nos negócios dele. Passo 6: a tela não oferece a opção mais ampla (desabilitada); pela API o servidor recusa com `422`. Mudança vale na hora, sem novo login. Com **Ver** desmarcado numa entidade, ela some e a API responde "Sem permissão para ver…".
- **Cobertura automatizada:** Integração `AdministracaoTests.Mudar_a_matriz_vale_na_hora_para_o_usuario`, `Tirar_o_ver_bloqueia_a_tela_inteira`, `Escopo_de_edicao_maior_que_o_de_ver_e_recusado`; `EscopoNegociosTests` (`Vendedor_com_escopo_proprios_ve_so_os_seus`, `Escopo_equipe_ve_os_da_equipe_e_nao_os_de_fora`, `Escopo_todos_ve_todos`, `Ve_todos_mas_so_edita_os_seus`, `Escopo_equipe_edita_o_do_colega`, `Nao_da_para_transferir_o_negocio_de_outro_para_si`, `Sem_permissao_de_excluir_da_403_mesmo_no_proprio`, `Escopo_de_exclusao_proprios_exclui_o_seu_e_nao_o_do_colega`, `Admin_exclui_qualquer_um`); `AutenticacaoIsolamentoTests` (isolamento entre empresas); Vitest `usePermissoes.spec.ts` e `permissoesApi.spec.ts` (novo); Unitário `MapaPermissaoRotasTests` (verbo × ação). A matriz em tela, além do e2e de ADM-15, é **manual**.

#### ADM-17 Ações do negócio e mesclagem
- **Objetivo:** confirmar as permissões que não são ver, criar, editar e excluir.
- **Pré-condições:** admin; usuário em perfil duplicado do Vendedor.
- **Passos:** 1. No perfil, na linha "Ações do negócio", desmarque **Ganhar e perder**, **Remanejar para outro funil** e salve. 2. Entre com o usuário e tente **Ganhar** e **Perder** um negócio, e mover para outro funil. 3. Volte e marque **Reabrir ganhos e perdidos**; reabra um negócio perdido. 4. Na linha "Duplicados" de Cliente, deixe **Mesclar registros duplicados** desmarcado e tente mesclar dois clientes.
- **Resultado esperado:** passo 2: recusado (`403`), mas mover de etapa continua permitido. Passo 3: reabre. Passo 4: recusado; marcado, a mesclagem exige poder editar os dois registros. Padrão: Vendedor ganha, perde e remaneja, não reabre; Gestor e Administrador reabrem.
- **Cobertura automatizada:** Integração `FechamentoNegocioTests.Perfil_sem_ganhar_perder_recebe_403`, `Vendedor_padrao_nao_reabre_e_gestor_reabre`; `FunilRegrasTests.Perfil_sem_permissao_de_remanejar_recebe_403_e_ainda_move_de_etapa`, `Vendedor_padrao_pode_remanejar_por_padrao`; `MesclagemTests.Perfil_sem_a_permissao_mesclar_e_recusado_e_o_gestor_pode`, `Mesclar_exige_poder_editar_os_dois_registros`, `Permissao_de_mesclar_e_por_entidade`; Unitário `MapaPermissaoRotasTests.Ganhar_perder_e_reabrir_tem_permissao_propria`, `MapaMesclagemTests`; Vitest `usePermissoes.spec.ts` ("ganhar/perder e reabrir…", "mesclar só vale com a flag…").

#### ADM-18 Permissões gerais do perfil
- **Objetivo:** confirmar as cinco permissões que valem em qualquer entidade.
- **Pré-condições:** admin; usuário em perfil duplicado do Gestor comercial.
- **Passos:** 1. No perfil, no bloco "Permissões gerais", desmarque **Exportar grades**, **Importar planilhas**, **Ver atividades de todos**, **Configurar marcadores (etiquetas)** e **Criar abas e alterar colunas das grades** (cada clique salva na hora). 2. Entre com o usuário e tente exportar uma lista, importar uma planilha, criar uma etiqueta e criar uma aba. 3. Abra **Atividades** com escopo "Todos".
- **Resultado esperado:** o servidor recusa exportar, importar, criar/editar/excluir etiqueta e criar aba ou mudar colunas (aplicar etiqueta num registro continua valendo, conforme a matriz). Com **Ver atividades de todos** desligado, o escopo de atividades não passa de "Da equipe" mesmo com "Todos" na matriz. Perfil novo e o Administrador têm as cinco ligadas; o Administrador não pode ser restringido.
- **Cobertura automatizada:** Integração `ContaEUsuariosTests.Exportar_desligado_recusa_as_buscas_de_exportacao_no_servidor`, `Importar_desligado_recusa_a_importacao_mas_nao_o_historico`, `Etiquetas_desligado_recusa_criar_editar_e_excluir_marcadores_mas_nao_aplicar`, `Grades_desligado_recusa_criar_aba_e_alterar_colunas_mas_nao_ler`, `Ver_atividades_de_todos_desligado_limita_o_escopo_a_equipe_mesmo_com_escopo_Todos`, `Perfil_novo_e_o_administrador_tem_todas_as_gerais_ligadas`, `Salvar_gerais_e_so_do_administrador_e_nao_vale_para_o_perfil_administrador`. Os cliques na tela são **manuais**.

#### ADM-19 Escopo de equipe inclui clientes e contatos de negócios da equipe
- **Objetivo:** confirmar a opção que amplia o que o vendedor vê em clientes e contatos.
- **Pré-condições:** admin; duas pessoas na mesma equipe (veja ADM-26); a colega tem um negócio com um cliente que o usuário não é responsável.
- **Passos:** 1. No perfil do usuário, ponha **Ver quais** de Clientes em **Da equipe**. 2. Deixe **Incluir clientes e contatos de negócios da equipe** desmarcado e abra **Clientes** como o usuário. 3. Marque a opção e abra a lista de novo.
- **Resultado esperado:** passo 2 não mostra o cliente da colega (a menos que o usuário seja responsável por ele). Passo 3 mostra o cliente e seus contatos. Com escopo "Próprios", a opção inclui os clientes dos negócios do próprio usuário. Padrão dos perfis: desligada.
- **Cobertura automatizada:** Integração `ModulosEEscopoEquipeTests.Escopo_equipe_inclui_clientes_e_contatos_de_negocios_da_equipe_so_com_a_opcao`, `Escopo_proprios_inclui_clientes_dos_negocios_do_proprio_usuario`, `Perfis_padrao_nascem_sem_a_opcao_de_escopo`.

#### ADM-20 Módulos por perfil e módulos da empresa
- **Objetivo:** confirmar que um módulo desligado some do menu e é recusado no servidor.
- **Pré-condições:** admin; usuário em perfil duplicado.
- **Passos:** 1. No perfil, bloco "Módulos", desmarque **Relatórios** (salva na hora). 2. Entre com o usuário e procure **Relatórios** no menu; tente abrir `/relatorios`. 3. Como admin, vá em **Configurações > Geral > Módulos do sistema** e desligue **Metas**. 4. Abra **Metas** como admin. 5. Religue os dois.
- **Resultado esperado:** passo 2: o item some, a rota volta ao resumo com aviso e o servidor responde `403` só para aquele perfil. Passo 3: "Metas desligado para a empresa." Passo 4: some e é recusado **inclusive para o admin**. Os dados ficam guardados. **Pedidos** aparece bloqueado quando as vendas são integradas a um ERP. Administrador não tem módulo desligado no perfil.
- **Cobertura automatizada:** Integração `ModulosEEscopoEquipeTests.Padrao_deixa_todos_os_modulos_ligados`, `Modulo_desligado_no_perfil_da_403_some_do_minhas_e_nao_afeta_os_outros`, `Modulo_desligado_na_empresa_vale_para_todos_inclusive_o_administrador`, `Aprovacao_de_proposta_e_negocio_segue_o_modulo_aprovacoes`, `Perfil_administrador_nao_pode_ter_modulos_desligados_e_modulo_invalido_e_recusado`, `Pedidos_com_vendas_integradas_ao_erp_continua_indisponivel_mesmo_com_o_modulo_ligado`, `Empresa_nao_altera_os_modulos_pelo_patch_de_empresas`; Unitário `ModulosRotasTests`; Vitest `usePermissoes.spec.ts` ("módulo desligado esconde as entidades dele, inclusive para o administrador").

#### ADM-21 Colaboradores no negócio e no cliente
- **Objetivo:** confirmar que o colaborador ganha acesso ao registro.
- **Pré-condições:** admin; vendedor Carlos (escopo "Próprios") e um negócio de outro vendedor.
- **Passos:** 1. Como o dono do negócio (ou admin), abra o negócio e, na aba de colaboradores, adicione o Carlos. 2. Entre como Carlos e abra o negócio. 3. Remova o Carlos dos colaboradores.
- **Resultado esperado:** passo 2: ele vê e edita o negócio. Passo 3: perde o acesso. Os contatos do cliente seguem os colaboradores do cliente. Ver ou editar a lista exige ver ou editar o registro.
- **Cobertura automatizada:** Integração `EscopoNegociosTests.Colaborador_passa_a_ver_e_editar_o_negocio`; Unitário `MapaPermissaoRotasTests.Colaboradores_exigem_ver_ou_editar_o_registro`. A aba na tela é **manual**.

#### ADM-22 Abas (visões) compartilhadas
- **Objetivo:** confirmar o compartilhamento e a trava de edição.
- **Pré-condições:** admin e vendedor com "Criar abas e alterar colunas" ligado.
- **Passos:** 1. Como admin, em **Negócios**, crie uma aba, compartilhe com um usuário ou equipe e marque a opção de só o dono alterar. 2. Entre como o vendedor e abra **Negócios**. 3. Tente editar e excluir a aba.
- **Resultado esperado:** o vendedor vê a aba, mas não edita nem exclui. Quem não faz parte do compartilhamento não a vê. Aba de outra empresa nunca aparece.
- **Cobertura automatizada:** Integração `VisualizacoesTests.Aba_compartilhada_com_equipe_ou_usuario_so_aparece_para_eles`, `So_o_dono_altera_aba_travada_e_muda_o_compartilhamento`, `Dono_e_quem_cria_e_nao_muda_e_dados_invalidos_sao_recusados`, `Aba_de_outra_empresa_nao_aparece`; E2E `visoes-precos.e2e.ts` "cria aba travada pela tela" e "vê a aba travada do admin mas não edita nem exclui".

#### ADM-23 Vendedor não acessa Configurações
- **Objetivo:** confirmar que a administração é só do Administrador.
- **Pré-condições:** vendedor `carlos@astcomercial.com`.
- **Passos:** 1. Entre como Carlos e olhe o menu. 2. Digite `/admin/perfis` na barra de endereço.
- **Resultado esperado:** o menu não tem **Configurações**. A URL volta ao resumo com o aviso "Sem permissão". Pela API, perfis, módulos, suporte, e-mails enviados, aparência (alterar), configuração do Ast, criar usuário e criar equipe respondem `403`. Rota que a matriz não conhece também é recusada (falha fechada).
- **Cobertura automatizada:** E2E `configuracoes.e2e.ts` "não vê o menu de configurações e não entra pela URL"; Integração `EscopoNegociosTests.Vendedor_nao_acessa_configuracoes_de_administrador`, `AdministracaoTests.Vendedor_nao_gerencia_perfis_mas_le_as_proprias_permissoes`, `AceiteAdministracaoTests.Vendedor_e_recusado_nas_areas_de_administracao` (novo, 11 rotas); Unitário `MapaPermissaoRotasTests.Matriz_de_permissoes_so_para_administrador`, `Rotas_desconhecidas_falham_fechadas`.

### 4.4 Usuários e equipes

#### ADM-24 Criar usuário
- **Objetivo:** confirmar o cadastro e as validações.
- **Pré-condições:** admin.
- **Passos:** 1. **Configurações > Usuários > Tabela de usuários** > **Novo usuário**. 2. Salve sem nome. 3. Digite um e-mail sem `@`. 4. Use o e-mail de um usuário que já existe. 5. Preencha nome, e-mail novo, **Perfil** e senha (use **Gerar**) e clique em **Salvar**.
- **Resultado esperado:** passos 2 a 4 recusam com a mensagem do campo ("O nome é obrigatório.", "E-mail inválido.", "Já existe um usuário com este e-mail."). Passo 5: "Usuário criado." e o usuário aparece na lista. A senha nunca volta na API. O novo usuário entra com a senha definida.
- **Cobertura automatizada:** E2E `aceite-administracao.e2e.ts` "ADM-24 e ADM-25" (novo); Integração `AdministracaoTests.Usuario_invalido_e_recusado`, `Email_invalido_ou_repetido_e_recusado`, `Senha_nunca_volta_na_api`; `SegurancaAcessoTests.Politica_e_aplicada_ao_criar_usuario_e_a_mensagem_diz_o_que_falta`.

#### ADM-25 Inativar, lista de inativos, reativar e transferir a carteira
- **Objetivo:** confirmar que quem sai perde o acesso e deixa a carteira com outra pessoa.
- **Pré-condições:** admin; um vendedor com negócios, clientes e atividades abertos.
- **Passos:** 1. Na **Tabela de usuários**, clique no ícone **Desativar** do vendedor. 2. Na janela "Desativar usuário", em "Transferir a carteira" marque o que passa, escolha **Quem recebe** e clique em **Desativar**. 3. No filtro de status, escolha **Inativos**. 4. Clique em **Ativar** na linha. 5. Tente desativar o único administrador.
- **Resultado esperado:** passo 2: "Usuário desativado e carteira transferida." Os itens abertos passam ao destino; o que já está fechado não muda. Sem escolher o destino: "Escolha quem recebe a carteira ou desmarque os itens." O vendedor desativado perde o acesso na hora e sai das listas de seleção. Passo 4: "Usuário ativado." Passo 5: "A empresa precisa ter ao menos um administrador ativo."
- **Cobertura automatizada:** E2E `aceite-administracao.e2e.ts` "ADM-24 e ADM-25" (novo, sem carteira); Integração `AdministracaoTests.Usuario_desativado_perde_o_acesso_na_hora`, `Ultimo_administrador_nao_pode_ser_removido`, `ContaEUsuariosTests.Usuario_inativado_continua_na_lista_de_inativos_e_pode_ser_reativado`, `Carteira_conta_so_o_que_esta_em_andamento`, `Transferir_carteira_move_so_os_tipos_escolhidos_e_so_o_que_esta_aberto`, `Transferir_carteira_valida_o_destino_e_nao_muda_nada_quando_recusa`, `Transferir_carteira_exige_permissao_para_editar_usuarios`. A janela com carteira é **manual**.

#### ADM-26 Equipes, responsável e membros
- **Objetivo:** confirmar a gestão de equipes e o efeito no escopo "Da equipe".
- **Pré-condições:** admin; dois vendedores com perfil de escopo "Da equipe" em Negócios.
- **Passos:** 1. **Configurações > Usuários > Equipes de usuários** > **Nova equipe**; digite o nome e **Salvar**. 2. Tente criar outra com o mesmo nome. 3. No ícone **Gerir membros**, escolha o primeiro vendedor com papel **Responsável (líder)** e clique em **Adicionar**; adicione o segundo como **Membro**. 4. Entre como o segundo e abra **Negócios**. 5. Como admin, remova o primeiro da equipe. 6. Exclua a equipe.
- **Resultado esperado:** passo 1: "Equipe criada." Passo 2: "Já existe uma equipe com este nome…". Passo 3: a coluna "Responsável" mostra o líder; adicionar quem já é membro recusa ("Este usuário já faz parte da equipe."). Passo 4: o segundo vê os negócios do primeiro. Passo 5: deixa de ver. Passo 6: "Equipe excluída." Os usuários continuam ativos. Usuário de integração não entra em equipe.
- **Cobertura automatizada:** E2E `aceite-administracao.e2e.ts` "ADM-26" (novo); Integração `AdministracaoTests.Equipe_com_nome_repetido_e_recusada`, `AceiteAdministracaoTests.Equipe_tem_responsavel_e_membros_e_cada_regra_do_vinculo_e_aplicada`, `Sair_da_equipe_tira_do_escopo_da_equipe_e_entrar_devolve` (novos), `EscopoNegociosTests.Escopo_equipe_ve_os_da_equipe_e_nao_os_de_fora`.

#### ADM-27 Usuário de integração (administração)
- **Objetivo:** confirmar a criação do usuário e da chave para sistemas externos.
- **Pré-condições:** admin.
- **Passos:** 1. **Configurações > Integrações > Usuários de integração** > **Novo usuário de integração**. 2. Informe **Nome**, **E-mail (identificador)**, **Descrição** e **Salvar**. 3. Copie o token mostrado. 4. Chame a API com o cabeçalho `X-Api-Key`. 5. Clique em **Regenerar token** e confirme. 6. Chame de novo com o token antigo. 7. Desative o usuário e chame com o token novo.
- **Resultado esperado:** passo 3: a janela avisa que o token não será mostrado de novo. Passo 4: responde `200`. Passo 6: `401`. Passo 7: `401`; ao ativar de novo volta a funcionar. A lista nunca mostra o token. Usuário comum (vendedor) não regenera token.
- **Cobertura automatizada:** Integração `AceiteAdministracaoTests.Usuario_de_integracao_entra_pela_chave_e_regenerar_invalida_a_anterior` (novo); `IntegracoesProntasTests` (chaves de API, área de Automações e integrações). A tela é **manual**.

### 4.5 Conta

#### ADM-28 Dados da empresa e fuso horário
- **Objetivo:** confirmar o cadastro da empresa e o efeito do fuso.
- **Pré-condições:** admin.
- **Passos:** 1. **Configurações > Geral > Dados da empresa**. 2. Apague o **Nome** e clique em **Salvar**. 3. Digite um e-mail inválido. 4. Preencha nome, razão social, cidade e um e-mail válido e **Salvar**. 5. No bloco "Fuso horário", troque **Fuso horário da conta** para outro (por exemplo Manaus) e **Salvar**. 6. Abra uma automação "Periodicamente" e um documento com data e hora.
- **Resultado esperado:** passo 2: recusa ("O nome da empresa é obrigatório."). Passo 3: "E-mail da empresa inválido." Passo 4 grava. Passo 5: as fórmulas de data e hora, os documentos e a hora das automações "Periodicamente" passam a seguir o novo relógio. Fuso inexistente: "Fuso horário inválido." O vendedor não altera nada disso.
- **Cobertura automatizada:** Integração `ContaEUsuariosTests.Fuso_da_empresa_muda_o_resultado_das_formulas_e_volta_ao_padrao`, `Fuso_invalido_e_recusado`, `Lista_de_fusos_traz_o_Brasil_com_a_hora_atual_e_vale_para_qualquer_usuario`, `Periodicamente_usa_o_relogio_da_conta_e_acompanha_a_troca_de_fuso`, `Resolucao_do_fuso_da_empresa_usa_o_cache_e_o_padrao`, `AceiteAdministracaoTests.Dados_da_empresa_validam_e_gravam_e_so_o_administrador_altera` (novo); Vitest `composables/__tests__/fusoConta.spec.ts`. A tela **Dados da empresa** é **manual**.

#### ADM-29 Aparência da empresa (logo, favicon, cores e nome)
- **Objetivo:** confirmar a marca nas telas internas, nas páginas públicas e nos e-mails.
- **Pré-condições:** admin; um arquivo PNG de logo (até 512 KB).
- **Passos:** 1. **Configurações > Geral > Aparência**. 2. Digite um **Nome exibido do sistema**. 3. Em **Logo**, clique em **Enviar** e escolha o PNG. 4. Informe uma **Cor principal** e uma **Cor de destaque** em `#RRGGBB`; tente `azul`. 5. Escolha uma cor de destaque muito clara. 6. **Salvar**. 7. Abra uma proposta pública e envie um e-mail de teste da proposta.
- **Resultado esperado:** passo 4: "Use o formato #RRGGBB." Passo 5: aviso de contraste. Passo 6: o menu, a aba do navegador, as páginas públicas (proposta e formulários externos) e os e-mails usam nome, logo e cores. Um SVG com script ou arquivo que não é imagem é recusado. A tela de login continua padrão. **Remover** volta ao padrão "AST Comercial". Só o admin altera; todos leem.
- **Cobertura automatizada:** Integração `AparenciaEmailsTests.Logo_valida_vira_endereco_publico_e_arquivo_perigoso_e_recusado`, `So_administrador_altera_a_aparencia_mas_todos_leem`, `Cores_sao_validadas_normalizadas_e_cor_ilegivel_gera_aviso`, `Marca_publica_so_traz_o_necessario_e_so_por_token_de_pagina_publica`, `Email_sai_com_cabecalho_da_marca_e_sem_marca_continua_igual`; Vitest `composables/__tests__/marca.spec.ts`. A conferência visual é **manual**.

#### ADM-30 Idioma, região e telefone por país
- **Objetivo:** confirmar o formato de números, moeda e datas e a máscara de telefone.
- **Pré-condições:** admin.
- **Passos:** 1. **Dados da empresa**, bloco "Idioma e região". 2. Em **Formato de números, moeda e datas** escolha **en-US**, em **País da conta (telefones)** escolha os Estados Unidos e **Salvar**. 3. Abra uma proposta e um cliente com telefone. 4. Volte para pt-BR e Brasil.
- **Resultado esperado:** passo 3: valores como `1,200.00` e a máscara de telefone dos EUA; envio por WhatsApp usa o código do país da conta, e cliente de outro país aparece com o DDI. Passo 4 volta ao padrão. Idioma ou país inválido: `422`. Os textos do sistema continuam em português.
- **Cobertura automatizada:** Integração `AparenciaEmailsTests.Idioma_da_conta_formata_o_documento_e_idioma_ou_pais_invalido_e_recusado`, `Whatsapp_usa_o_ddi_do_pais_da_conta`; Vitest `formatosRegionais.spec.ts`, `idiomaConta.spec.ts`.

#### ADM-31 Acesso do suporte: liberar, somente leitura, revogar e auditoria
- **Objetivo:** confirmar que o suporte só entra com a liberação do cliente, pelo tempo e no modo escolhidos.
- **Pré-condições:** admin; `Suporte:ChavePlataforma` configurada; o time de suporte com a chave.
- **Passos:** 1. **Configurações > Usuários > Acesso do suporte**, bloco "Política": deixe **Pedir liberação (padrão)**. 2. Peça ao suporte para entrar em `/suporte/entrar`. 3. Em "Liberar acesso", informe **Por quantas horas** = 2, **Modo** = **Somente leitura**, **Motivo** e clique em **Liberar acesso**. 4. O suporte entra e tenta alterar um registro. 5. Clique em **Revogar agora**. 6. Veja a seção "Registro de acessos do suporte" e **Ver registro** em uma liberação.
- **Resultado esperado:** passo 2: recusa ("A empresa não liberou o acesso do suporte."). Passo 3 libera; uma segunda liberação seguida recusa ("Já existe uma liberação vigente…"); motivo curto (< 5 caracteres) e horas fora de 1 a 72 também recusam. Passo 4: faixa "Acesso do suporte em modo somente leitura" e o servidor recusa a alteração. Passo 5: a sessão do suporte termina na próxima ação. Passo 6: cada entrada, ação e revogação está listada, com quem fez. Em modo **Leitura e escrita**, a auditoria mostra o nome do suporte como autor das alterações. Política **Permitir**: entra por 4 horas, só leitura, sem pedir. Chave errada não abre nada.
- **Cobertura automatizada:** Integração `SuporteTests` (7 testes: `Sem_liberacao_o_suporte_nao_entra_e_chave_errada_nao_abre_nada`, `Somente_leitura_e_aplicado_no_servidor_e_tudo_fica_registrado`, `Leitura_e_escrita_altera_e_a_auditoria_mostra_quem_foi`, `Revogar_encerra_a_sessao_na_hora_e_expirar_tambem`, `Liberacao_exige_administrador_motivo_prazo_valido_e_nao_se_sobrepoe`, `Politica_permitir_libera_somente_leitura_sem_pedido_e_o_padrao_e_pedir`, `Token_comum_nao_ganha_poder_de_suporte_e_a_entrada_exige_a_chave_do_servidor`). **Manual** a entrada pela tela `/suporte/entrar` com a chave real da plataforma.

#### ADM-32 E-mails enviados e cópia oculta
- **Objetivo:** confirmar que o sistema envia a cópia e registra sem guardar o conteúdo.
- **Pré-condições:** admin; SMTP configurado (em desenvolvimento, o Mailpit).
- **Passos:** 1. **Configurações > Geral > E-mails enviados**. 2. Em **Enviar cópia oculta dos e-mails do sistema para** digite `arquivo@suaempresa.com.br` e **Salvar**. 3. Envie uma proposta por e-mail. 4. Volte à tela e clique em **Atualizar**. 5. Filtre por **Origem** e **Situação**. 6. Digite um e-mail inválido na cópia.
- **Resultado esperado:** o destinatário não vê a cópia; o endereço da cópia recebe. A lista mostra data, destinatário, "Cco", assunto, origem e situação; falha mostra o erro. O corpo e os anexos não são guardados. Passo 6: "E-mail inválido." Vazio: sem cópia.
- **Cobertura automatizada:** Integração `AparenciaEmailsTests.Copia_oculta_e_registro_dos_emails_enviados_sem_guardar_corpo_nem_anexo`, `Email_sai_com_cabecalho_da_marca_e_sem_marca_continua_igual`. **Manual** o envio com SMTP real.

#### ADM-33 Registro de alterações (auditoria)
- **Objetivo:** confirmar que as alterações ficam registradas com autor e sem segredos.
- **Pré-condições:** admin e um vendedor.
- **Passos:** 1. Como admin, edite o título de um negócio e o nome de um cliente. 2. Abra o negócio e vá na aba **Histórico**. 3. Redefina a senha de um usuário (ADM-14). 4. Peça ao time técnico para consultar `odata/RegistrosAlteracao` filtrando por `EntidadeAlvo eq 'Usuario'`.
- **Resultado esperado:** passo 2: a alteração aparece com quem fez, quando e o que mudou (antes e depois). Passo 4: há o registro do usuário com o autor, sem nenhum campo de senha, hash, token ou chave. Outra empresa não vê esses registros. Dados pessoais marcados (LGPD) aparecem como `[OCULTO]` para quem não é admin. Alterações feitas pelo suporte mostram o nome dele.
- **Cobertura automatizada:** Integração `AceiteAdministracaoTests.Auditoria_guarda_quem_alterou_o_que_nunca_guarda_senha_e_nao_atravessa_empresas` (novo), `SuporteTests.Leitura_e_escrita_altera_e_a_auditoria_mostra_quem_foi`, `LgpdTests` (máscara na auditoria), `InteracoesMarcadoresAutomacaoTests` (histórico com tipo de interação); Unitário `MapaPermissaoRotasTests.Historico_de_alteracoes_so_le_e_exige_ver_em_alguma_entidade_comercial`. A aba **Histórico** na tela é **manual**. Ver a divergência sobre o item de menu na seção 7.

#### ADM-34 Automações em execução (só como referência)
- **Objetivo:** localizar a fila e entender o que ela mostra. O aceite do comportamento das automações é feito na área de Automações.
- **Pré-condições:** admin; ao menos uma automação já executada.
- **Passos:** 1. **Configurações > Geral > Automações em execução**. 2. Filtre por status (Pendente, Em execução, Concluído, Falha, Falha definitiva, Cancelado). 3. Use o botão **Atualizar agora** e o alternador de atualização automática.
- **Resultado esperado:** a tabela mostra automação, gatilho, registro, status, tentativas, próxima tentativa e data de criação, paginada de 25 em 25. Só o admin acessa.
- **Cobertura automatizada:** **manual** (referência). A fila e as execuções são exercitadas pelos testes de Automações (`AutomacoesTests`, `AutomacoesAcoesTests`).

### 4.6 Ast (assistente)

#### ADM-35 Ast: não configurado, configuração e desligado
- **Objetivo:** confirmar o estado inicial, a configuração só pelo admin e o aviso quando está desligado.
- **Pré-condições:** empresa sem Ast configurado; admin e vendedor.
- **Passos:** 1. Como vendedor, olhe a barra do cabeçalho e abra o painel do Ast. 2. Como admin, clique em **Configurar** no cabeçalho (ou **Configurações > Geral > Ast (IA)**). 3. Marque **Ast ligado nesta empresa** sem informar a chave e clique em **Salvar**. 4. Escolha o provedor, informe **URL da API**, **Modelo**, **Chave da API** e **Limite de tokens**, deixe desligado e **Salvar**. 5. Como vendedor, pergunte algo ao Ast. 6. Como admin, ligue o Ast e clique em **Testar conexão** (com chave real). 7. Clique em **Remover chave**. 8. Em **Módulos do sistema**, desligue **Ast (assistente)**.
- **Resultado esperado:** passo 1: o campo "Ast não configurado" (o vendedor vê a dica "Peça ao administrador para ligar o Ast."; o admin vê o link **Configurar**). Passo 3: recusa ("Informe a chave da API para habilitar o Ast."). URL `http://` fora de servidor local também recusa; limite fora de 100 a 8000 recusa. Passo 4: salvo; a chave não aparece de volta nem na auditoria (a tela mostra só o final da chave, em "salva: …"). Passo 5: "O Ast está desligado nesta empresa…". Passo 6: com a chave real, o teste responde e o vendedor passa a conversar, sempre dentro do que ele pode ver. Passo 7 volta ao "não configurado". Passo 8: o Ast some do menu e as rotas `/api/ast/*` respondem `403`. O vendedor nunca lê nem grava a configuração.
- **Cobertura automatizada:** Integração `AceiteAdministracaoTests.Ast_nasce_nao_configurado_e_a_configuracao_e_so_do_administrador`, `Ast_configurado_guarda_a_chave_so_no_servidor_e_desligado_recusa_as_perguntas` (novos), `ModulosEEscopoEquipeTests.Modulo_desligado_no_perfil_da_403_some_do_minhas_e_nao_afeta_os_outros` (caso `ast`); Unitário/chamada ao provedor `Ast/AstTests.cs` (formato OpenAI, erros legíveis, URL https ou local, rotas livres). **Manual** a resposta real do modelo (precisa de chave de um provedor).

## 5. Matriz de cobertura

Legenda: **I** integração · **U** unitário do servidor · **V** vitest · **E** e2e · **M** manual (parte do cenário). `+` = escrito nesta tarefa.

| Cenário | I | U | V | E | M |
|---|:-:|:-:|:-:|:-:|:-:|
| ADM-01 Entrar | ✔ | | | ✔ | |
| ADM-02 Senha errada ou vazios | ✔ + | | | ✔ | |
| ADM-03 Renovação e sessão vencida | ✔ + | | ✔ | ✔ | ✔ (navegador) |
| ADM-04 Logout só da sessão atual | ✔ | | | | ✔ |
| ADM-05 Política de senha | ✔ | ✔ | ✔ | | ✔ (tela) |
| ADM-06 Histórico de senhas | ✔ | | | | |
| ADM-07 Validade e aviso | ✔ | ✔ | | | ✔ (faixa) |
| ADM-08 Senha vencida | ✔ | | | | ✔ (tela) |
| ADM-09 Minha conta, trocar senha | ✔ | | | | ✔ (tela) |
| ADM-10 Ativar e desativar MFA, QR | ✔ | ✔ | | | ✔ (app real) |
| ADM-11 Login com código | ✔ | ✔ | | | ✔ (app real) |
| ADM-12 Recuperação e bloqueio | ✔ | | | | |
| ADM-13 Exigir de todos | ✔ | | | | ✔ (app real) |
| ADM-14 Admin redefine senha e MFA | ✔ + | ✔ | | | ✔ (tela) |
| ADM-15 Perfis: criar, duplicar, renomear, excluir | ✔ + | | ✔ + | ✔ + | ✔ (transferir) |
| ADM-16 Escopo por ação | ✔ | ✔ | ✔ + | ✔ | |
| ADM-17 Ações do negócio e mesclar | ✔ | ✔ | ✔ | | |
| ADM-18 Permissões gerais | ✔ | | | | ✔ (cliques) |
| ADM-19 Escopo de equipe ampliado | ✔ | | | | |
| ADM-20 Módulos | ✔ | ✔ | ✔ | | |
| ADM-21 Colaboradores | ✔ | ✔ | | | ✔ (aba) |
| ADM-22 Abas compartilhadas | ✔ | | | ✔ | |
| ADM-23 Vendedor sem Configurações | ✔ + | ✔ | | ✔ | |
| ADM-24 Criar usuário | ✔ | | | ✔ + | |
| ADM-25 Inativar, reativar, carteira | ✔ | | | ✔ + | ✔ (carteira) |
| ADM-26 Equipes | ✔ + | | | ✔ + | |
| ADM-27 Usuário de integração | ✔ + | | | | ✔ (tela) |
| ADM-28 Dados da empresa e fuso | ✔ + | | ✔ | | ✔ (tela) |
| ADM-29 Aparência | ✔ | | ✔ | | ✔ (visual) |
| ADM-30 Idioma, região, telefone | ✔ | | ✔ | | |
| ADM-31 Acesso do suporte | ✔ | | | | ✔ (entrada real) |
| ADM-32 E-mails enviados e Cco | ✔ | | | | ✔ (SMTP real) |
| ADM-33 Registro de alterações | ✔ + | ✔ | | | ✔ (aba) |
| ADM-34 Automações em execução | | | | | ✔ (referência) |
| ADM-35 Ast | ✔ + | ✔ | | | ✔ (provedor real) |

## 6. Lacunas e testes adicionados

**Antes desta tarefa:** 26 dos 35 cenários tinham cobertura automatizada razoável do que o servidor faz. ADM-34 é referência manual por natureza. Os outros 8 tinham buraco relevante: ADM-03 (renovação e vencimento do token, só o logout era testado), ADM-14 (senha redefinida pelo admin), ADM-15 (renomear perfil), ADM-26 (equipes: só o nome repetido era testado), ADM-27 (usuário de integração), ADM-28 (dados da empresa; o fuso já era testado), ADM-33 (auditoria sem segredos) e ADM-35 (o Ast só tinha testes do formato da chamada ao provedor, nenhum da API). Também não havia e2e de usuário, perfil duplicado e equipe pela tela. **Depois:** os 8 passaram a ter teste de integração; ADM-15, ADM-24, ADM-25 e ADM-26 ganharam e2e (a rodar pelo integrador). Ficam sem automação só as partes manuais listadas abaixo e o ADM-34.

**Escrito agora (24 casos de integração, 6 de vitest, 3 e2e):**

| Arquivo | Camada | Qtde | O que cobre |
|---|---|---|---|
| `tests/AST.Comercial.Tests/Integracao/AceiteAdministracaoTests.cs` | Integração | 13 métodos (24 casos, com a `Theory` de 11 rotas) | Login sem campos e mensagem igual para usuário desconhecido; renovação troca o refresh e invalida o antigo; refresh vencido, desconhecido e vazio; token de acesso vencido (`401`); redefinir senha revoga o refresh e a senha antiga não entra; renomear perfil; equipe com responsável e membros, regras do vínculo e exclusão; sair da equipe tira do escopo; usuário de integração (chave, regenerar, inativar); auditoria sem segredo e isolada por empresa; dados da empresa (validação, gravação, permissão); 11 rotas de administração recusadas ao vendedor; Ast não configurado, configuração só do admin, chave que não volta, desligado. |
| `AST.Comercial.Web/src/components/admin/permissoes/__tests__/permissoesApi.spec.ts` | Vitest | 6 | Ordem e rótulos dos escopos; duplicar, renomear e excluir perfil (corpo e URL); mensagem do servidor chega à tela; carregar e salvar a matriz. |
| `AST.Comercial.Web/e2e/aceite-administracao.e2e.ts` | E2E | 3 | ADM-24 e ADM-25 (criar, desativar, ver nos inativos, reativar); ADM-15 (duplicar, renomear e excluir perfil); ADM-26 (criar equipe, responsável, excluir). Cada um limpa o que criou. **Não foram executados**: o integrador precisa rodá-los (ver relatório). |

**Continua manual, e por quê:**
- Tudo que depende do aplicativo autenticador real (ADM-10, 11, 13): o servidor é testado com o algoritmo TOTP e os vetores da RFC 6238, mas ler o QR no celular só se confere à mão.
- Telas sem e2e: Segurança, Minha conta, Dados da empresa, Aparência (visual), Acesso do suporte, E-mails enviados, Usuários de integração, faixa de aviso de senha. O servidor está coberto; a tela depende de ajustes de data (senha vencida) ou de contas reais.
- Entrada do suporte com a chave real da plataforma (ADM-31), envio por SMTP real (ADM-32), resposta de um provedor de IA (ADM-35).
- ADM-34 é só referência; o comportamento é aceito na área de Automações.

## 7. Pendências e riscos conhecidos

**Divergências entre a documentação e o código (o código manda):**
1. `docs/paridade-configuracao-ploomes.md`, item 6.5, diz "sem QR code, só chave e link". O código já mostra o QR (`MfaController`, teste `Configurar_mfa_devolve_o_qr_code_do_link_para_o_proprio_usuario`). A tabela precisa ser atualizada.
2. O item de menu **Registro de alterações** (`/admin/atividades`) tem a descrição "quem alterou o quê e os acessos ao sistema", mas abre a lista de **atividades** (tarefas), com a nota "O filtro por usuário depende de a atividade registrar o responsável…". A auditoria de verdade está na aba **Histórico** dos registros, em `odata/RegistrosAlteracao` e no registro do acesso do suporte. Falta uma tela de auditoria geral. É o ponto que mais pode surpreender o cliente.
3. A tela promete "As sessões abertas desse usuário foram encerradas" ao redefinir senha ou MFA. O servidor revoga o **refresh token**, mas o token de acesso já emitido **continua valendo até vencer (no máximo 60 minutos)**. O mesmo vale para **Sair**: só impede a renovação. Inativar o usuário, ao contrário, corta o acesso na hora. Não corrigido (mudaria a validação do token em todas as chamadas); a decisão é do dono.

**Riscos e limites:**
- A chave de assinatura do token (`Jwt:Chave`) vem de exemplo no `appsettings.json`: trocar antes de publicar.
- Sem `DataProtection:Pasta` persistente, o MFA de todos se perde a cada publicação.
- Não há "Esqueci minha senha": a recuperação é sempre pelo administrador (**Redefinir senha**). Não há lista de sessões ativas nem "sair de todos os dispositivos".
- A política de senha só vale para senhas novas; as atuais continuam até a próxima troca.
- O papel **Responsável (líder)** da equipe é só identificação; não concede permissão.
- A tela de login não leva a marca da empresa (o sistema só sabe a empresa depois do login). A logo enviada em **Aparência** não entra nos PDFs (os PDFs usam a "URL da logo nos documentos" de Dados da empresa).
- A **Tabela de usuários** carrega os 100 primeiros; acima disso a busca localiza os demais.
- Foto do usuário só por URL (não há envio de arquivo; item 3.10 da paridade).
- Atrás de balanceador, sem os cabeçalhos encaminhados, o IP real não vai para o registro de acessos e o limite de taxa.
- Bug antigo e conhecido (HANDOFF, seção 8): alterar um **Campo** grava na auditoria o `EntidadeAlvo` do campo com o id do campo, e o histórico do cliente nº 3 mostra a alteração do campo nº 3. Afeta a leitura da auditoria; depende de decisão do dono.
