# Aceite: campos, formulários, formulários externos e produtos

Documento de aceite da área 03 do AST Comercial. Prefixo dos cenários: **CAM**.
Base: branch `wt/campos`, partida no commit `d7f573f`. Os itens da paridade citados (ex.: 2.6) estão em `docs/paridade-configuracao-ploomes.md`.

## 1. Visão geral

Esta área define quais dados o CRM guarda e como a equipe os preenche. Reúne quatro blocos:

1. **Campos personalizados** (Configurações > Geral > Campos e formulários > aba Campos): 21 tipos, obrigatoriedade, permissão por campo, máscara, valor único, vários valores, listas de opções compartilhadas, limite de itens, fórmulas, regras entre campos, LGPD e títulos em outros idiomas.
2. **Formulários de cadastro** (mesma tela, aba Formulários): seções, ordem, rótulo, dica e largura por entidade, com "Visível para" na seção. O funil escolhe o formulário completo e o formulário rápido do negócio.
3. **Formulários externos** (Configurações > Geral > Formulários externos): páginas públicas `/f/{token}` que criam cliente, contato e negócio, com proteções contra robôs e abuso.
4. **Produtos** (menu Produtos e Configurações): cadastro, famílias, grupos, listas de preço, kits, campos de produto por grupo, filtro por campo e produtos no negócio.

O servidor aplica as regras. A tela repete algumas só para avisar mais cedo (por exemplo, obrigatório do formulário de cadastro). Onde isso muda o resultado, o cenário diz.

## 2. O que foi entregue

### 2.1 Campos personalizados (itens 2.1 a 2.6, 2.9 a 2.12, 2.16, 2.19, 2.20, 2.24, 3.11)

**Onde:** Configurações > Geral > Campos e formulários > aba **Campos**. Escolha a entidade (Negócios, Clientes, Contatos, Atividades, Produtos, Propostas, Usuários, Equipes) e use **Novo** para criar ou clique na linha para editar. O botão **Ordenar campos personalizados** define a ordem da aba Dados e a ordem de cálculo das fórmulas. Campos do sistema (coluna Origem = Sistema) podem ser renomeados, ocultados e ter regras, mas não mudam de tipo nem aceitam cálculo, valor único ou vários valores.

**Quem pode:** quem tem permissão de configurar formulários/campos (administrador por padrão). Qualquer usuário lê os campos e grava valores em registros que pode editar. Vendedor não cria nem altera campo (403).

**Tipos** (botões do modal "Novo campo"): Texto simples, Texto longo, Número inteiro, Número com decimais, Moeda, Percentagem, Lista de opções, Lista de múltipla escolha, Data, Data e hora, Checkbox, Email, Telefone, Imagem, Referência a cadastro, Arquivo (anexo), Duração (horas e minutos), Cor, Data relativa (calculada), Consentimento (aceite de termo) e Assinatura (desenho).

**Seções do modal e o que o servidor faz:**

| Seção | Configuração | Regra aplicada no servidor |
|---|---|---|
| Configurações básicas | Título, Texto informativo (dica), títulos en-US e es, opções da lista, cadastro de referência, origem das opções, parâmetros de Duração, Cor, Data relativa e Consentimento | A tela limita o título a 80 caracteres. Referência só aponta para cliente, contato, negócio, produto ou usuário da própria empresa e não troca de cadastro depois de criada. |
| Configurações avançadas | Tamanho mínimo e máximo, valor mínimo e máximo, **Máscara de entrada**, **Valor único**, **Vários valores**, tamanho e tipos do anexo, **Limitar itens listados**, **Dado pessoal (LGPD)**, **Exibir como interruptor**, **Cálculo automático (fórmula)** | Máscara só em Texto simples (9 = dígito, A = letra, * = qualquer caractere). Valor único compara sem espaços e sem diferenciar maiúsculas (telefone compara só os dígitos). Ligar valor único com valores repetidos é recusado com a contagem. Vários valores: texto, e-mail, telefone, número e anexo, até 50 itens, cada um validado. Anexo: 10 MB por padrão, máximo 25 MB, executáveis e scripts sempre bloqueados, o servidor confere o conteúdo real do arquivo. |
| Configurações de obrigatoriedade | **Obrigatório**, "Tornar obrigatório quando…" (fórmula), **Obrigatório para** (usuários, equipes, perfis) | Exige o valor ao gravar, inclusive quando a tela não envia o campo. Mensagem: `Preencha o campo "Nome do campo".` Campo calculado nunca é exigido. |
| Configurações de edição e bloqueio | **Somente leitura**, "Bloquear a edição quando…" (fórmula), **Quem pode editar** | Quem não pode editar recebe 403 ao tentar mudar o valor. Reenviar o mesmo valor é aceito. |
| Configurações de visualização | **Visível**, "Ocultar este campo quando…" (fórmula), **Quem pode ver** | Quem não vê não recebe o valor na leitura e recebe 403 ao gravar. Campo oculto por fórmula deixa de ser exigido. |
| Regras pelo valor de outro campo | "Quando [campo] [condição] [valor] então [ação]" (mostrar, esconder, tornar obrigatório, opcional, somente leitura, liberar) | Avaliadas no estado do campo e ao gravar. Só depois de salvar o campo. |

**Outras entregas:**

- **Listas de opções** (aba Listas de opções): listas reutilizáveis. Mudar a lista muda todos os campos que a usam. Opção em uso é inativada ao remover, nunca apagada.
- **Fórmulas:** campo calculado é gravado ao criar e recalculado ao editar o registro ou os campos que ele usa. Valor enviado para campo calculado é ignorado.
- **Permissão por campo** (2.6): "Quem pode ver", "Quem pode editar", "Obrigatório para". Lista vazia vale para todos. Vale também para campos do sistema (editar e obrigatório).
- **Títulos em outros idiomas** (2.24): `RotuloEnUs` e `RotuloEs`. Formulários e documentos usam o idioma da conta; sem tradução vale o português.
- **Campos em usuário e equipe** (3.11): entram em fórmulas e documentos.
- **LGPD:** campo "Dado pessoal" entra na exportação do titular, é trocado na anonimização e tem o valor antigo escondido da auditoria para quem não é administrador. Botões **Exportar dados pessoais**, **CSV** e **Anonimizar** no cliente pessoa física e no contato (só administrador). A anonimização exige digitar o nome do registro e não tem volta.
- **Checklist com campos** (1.19): item do checklist da etapa pode ser ligado a um campo do negócio. Conclui sozinho quando o campo é preenchido e segura avançar e ganhar. Configurado em Configurações > Funis.

### 2.2 Formulários de cadastro (itens 2.7, 2.8, 1.11)

**Onde:** Configurações > Geral > Campos e formulários > aba **Formulários**. Lista por entidade (Negócio, Cliente, Contato, Atividade, Produto, Proposta, Sua empresa, Usuário, Equipe). O formulário marcado **em uso** é o das telas. Os demais ficam em "Não usados nas telas" e viram o padrão com **Usar nas telas**.

- **Novo formulário** (botão `+`, modal "Novo Formulário": Nome, Entidade, **Criar**). Nome repetido na mesma entidade é recusado (409). Nome em branco, 422. Só um formulário padrão por entidade: marcar um desmarca o anterior.
- **Nova seção** (Nome da seção, Colunas de 1 a 3, Colapsável, Inicia colapsada, **Visível para**). **Adicionar campo** (Campo, Rótulo, Placeholder, Dica, Seção, Largura em colunas de 1 a 3, Obrigatório, Visível, Somente leitura).
- **Visível para** na seção: quem não vê a seção não vê os campos dela, e o valor de um campo que só existe nessa seção também é escondido pelo servidor. Administrador sempre vê.
- **Formulário por funil** (1.11): no editor do funil, os campos **Formulário do negócio** (aba Dados) e **Formulário rápido (novo negócio)**. Formulário em uso por um funil não pode ser excluído nem mudar de entidade.
- Empresas novas já nascem com os formulários "Negócios", "Negócios (mini)" e "Propostas".
- As telas de cliente, contato, negócio, produto, atividade e proposta seguem o formulário: seções, ordem, rótulos, largura, campos personalizados e campos ocultos.

### 2.3 Formulários externos (item 11.2)

**Onde:** Configurações > Geral > Formulários externos. **Quem pode:** quem tem permissão de formulários (administrador). Vendedor e anônimo recebem 403 e 401 nas rotas de administração.

- **Novo formulário:** Nome (uso interno), Título da página, Texto de introdução, lista de **Campos** (do cliente, do contato e do negócio, inclusive personalizados; rótulo editável, **Obrigatório**, subir, descer, remover), **Funil**, **Etapa**, **Responsável** (Um usuário fixo ou Rodízio entre usuários), **Etiqueta do negócio**, "Se o cliente ou contato já existir" (Usar o existente por CNPJ ou e-mail, ou Criar novo mesmo assim), **Mensagem de agradecimento** e **Redirecionar para** (opcional).
- O nome do cliente é sempre pedido. Pedir dado do contato exige incluir o nome do contato. Campo obrigatório do cadastro do negócio precisa estar no formulário. Tipos sem sentido para o público (Imagem, calculado) não são oferecidos.
- **Cartão do formulário:** interruptor Ativo/Desativado, link público, **Copiar link**, **Copiar iframe**, **Abrir**, contagem de envios, **Envios** (data, cliente "(novo)" ou "(já existia)", negócio), editar e excluir.
- **Página pública** `/f/{token}`: token de 256 bits, sem login, sem cache e sem indexação, com a marca da empresa. Não expõe ids internos. Formulário desativado ou excluído responde "Formulário não encontrado".
- **Envio:** cria (ou reaproveita) o cliente, cria o contato e o negócio no funil e etapa escolhidos, grava os campos personalizados, aplica a etiqueta, registra a nota "Formulário externo: {nome}" e dispara as automações de criação. Tudo ou nada: falha na gravação desfaz tudo.
- **Proteções:** campo escondido (honeypot) preenchido responde sucesso sem gravar; limite de 10 envios por IP em 10 minutos por formulário e 300 por hora por formulário (resposta 429); validação de obrigatório, tipo e máscara no servidor; corpo de até 128 KB.
- **Depois do envio:** a página mostra a mensagem de agradecimento (padrão: "Recebemos suas informações. Obrigado!") ou leva o visitante ao endereço de redirecionamento (só `http` e `https`).

### 2.4 Produtos (itens 8.1 a 8.4, 2.21, 1.24)

- **Cadastro** (menu Produtos > **Novo produto**, modal "Novo produto"): Nome (obrigatório na tela), Código, Moeda, Preço base e Custo com máscara de moeda (os dígitos entram pelos centavos), **Unidade** em lista (Unidade, Hora, Mês, Ano, Licença, Usuário, Kg, Metro, Caixa ou "Outra…" com texto livre). **Criar e abrir** leva ao detalhe com as abas Dados, Preços, Negócios, Propostas e Histórico. Na aba Dados: Categoria (Produto, Serviço, Assinatura), Família, Grupo, "Disponível para venda", Descrição e campos personalizados do formulário de produto.
- **Famílias e grupos** (8.1): Configurações > Opções pré-cadastradas > Famílias de produto e Grupos de produto. Grupo pertence a uma família. Família com grupos ativos não pode ser excluída (422). Exclusão é lógica: o item some das telas.
- **Listas de preço** (8.2): Configurações > Propostas e vendas > Listas de preço, e menu Produtos > aba Listas de preço. Moeda, vigência (início e fim), **Lista padrão (desmarca a anterior)**, **Copiar preços base** (cria os que faltam; sobrescreve só se marcado **Sobrescrever preços já existentes na lista**). A lista padrão vigente sugere o preço ao adicionar o produto no negócio. A aba Preços do produto mostra e edita o preço por lista.
- **Kits** (8.3): produto composto por partes, com grupos "escolha apenas um", partes opcionais e preço fixo do kit ou soma das partes (com lista de preço). Ao adicionar o kit no negócio ou na proposta, abre a escolha das partes. Ciclos (o kit contendo a si mesmo, direta ou indiretamente) são recusados. **Divergência:** não existe tela para montar a estrutura do kit; ela é gravada pela API `PUT /odata/Produtos@Kit({id})` (ver seção 7).
- **Campos de produto por grupo** (8.4): em Campos > Produtos, "Vale para os grupos". O campo só aparece e só é exigido para produtos do grupo.
- **Referência limitada a grupos** (2.21): campo de Referência a Produto aceita "Grupos permitidos"; produto de fora é recusado e não é oferecido na busca.
- **Campo como filtro de produto** (2.21): campo de Produto marcado "Usar como filtro de produto" vira filtro na lista de produtos (parâmetro `?campo=id:valor`, até 10 filtros).
- **Produtos no negócio** (1.24): aba Produtos do negócio, com busca, quantidade, preço, desconto e total. Valor do negócio pode seguir a soma dos itens.

## 3. Configuração necessária em produção

| Chave | Para quê |
|---|---|
| `App:UrlPublica` | Endereço usado no link do formulário externo e nos e-mails. Sem ela o link usa a origem do navegador do admin. |
| `Arquivos:Pasta` | Pasta persistente e com backup para anexos e assinaturas de campos. O proxy precisa aceitar corpo de ~26 MB. |
| Cabeçalhos encaminhados | Atrás de balanceador, `X-Forwarded-For` correto para o limite por IP e para o IP gravado no aceite. |
| Hospedagem do front | Não enviar `X-Frame-Options: DENY` em `/f/*` (iframe do formulário externo). |
| `Email:Smtp` | Só se automações disparadas pelo envio mandarem e-mail. |

Nenhuma conta externa é necessária nesta área.

## 4. Roteiro de aceite do cliente

Convenções: admin = `admin@astcomercial.com` / `admin123`. Vendedor = `carlos@astcomercial.com` / `Demo@2026!` (também `wania@`, `rafael@`, `juliana@`). Crie dados com nomes que comece por "Aceite" para achar e limpar depois.
"Cobertura": **INT** = teste de integração em `tests/AST.Comercial.Tests/Integracao` (ou unitário em `Campos/`), **VIT** = vitest, **E2E** = Playwright em `AST.Comercial.Web/e2e`. Os testes novos desta rodada estão marcados com (novo).

### Campos personalizados

#### CAM-01: Criar um campo de texto com máscara e valor único
| | |
|---|---|
| **Objetivo** | Configurar um campo pela tela e ver o servidor aplicar a máscara e a unicidade. |
| **Pré-condições** | Admin logado. Dois negócios abertos. |
| **Passos** | 1. Configurações > Campos e formulários > aba Campos > card **Negócios** > **Novo**. 2. Botão **Texto simples**. 3. Título do campo: `Aceite Placa`. 4. Texto informativo: `Placa do veículo`. 5. Abra **Configurações avançadas**, em Máscara de entrada digite `AAA-9999` e ligue **Valor único**. 6. **Salvar**. 7. Abra o negócio 1 > Editar. No campo Aceite Placa digite `XYZ-1234` e salve. 8. No negócio 2 repita `XYZ-1234`. 9. No negócio 2 digite `XY-12345`. |
| **Resultado esperado** | Passo 6: aviso "Campo salvo.". Passo 7: salva. Passo 8: recusa com "Já existe Negócio com Aceite Placa = XYZ-1234. Registro #…". Passo 9: recusa com "O campo "Aceite Placa" deve seguir o formato AAA-9999 (ex.: AAA-0000)." A dica aparece abaixo do campo. |
| **Cobertura** | E2E `aceite-campos.e2e.ts` "admin configura pela tela e o servidor aplica máscara e valor único" (novo; passos 1 a 6 pela tela, 7 a 9 pela API). INT `CamposMascaraUnicoTests` (`Mascara_aceita_o_valor_no_formato_e_recusa_o_resto`, `Valor_unico_recusa_repetido_comparando_sem_espacos_nem_maiusculas`, `Valor_unico_em_telefone_compara_so_os_digitos`, `Ligar_valor_unico_com_repetidos_e_recusado_e_informa_quantos`). VIT `mascaraCampo.spec.ts`. Digitar na tela dos passos 7 a 9: manual. |

#### CAM-02: Campo obrigatório
| | |
|---|---|
| **Objetivo** | Garantir que o campo marcado como obrigatório seja exigido sempre, mesmo quando a tela não o envia. |
| **Pré-condições** | Admin. Um campo de Produtos com **Obrigatório** ligado (Configurações de obrigatoriedade). Um produto existente. |
| **Passos** | 1. Abra o produto > aba Dados. 2. Deixe o campo obrigatório vazio e **Salvar**. 3. Preencha e **Salvar**. 4. Apague o valor e **Salvar** de novo. |
| **Resultado esperado** | Passos 2 e 4: recusa com `Preencha o campo "…"`. Passo 3: "Produto salvo.". Campo calculado por fórmula nunca é exigido. |
| **Cobertura** | INT `AceiteCamposTests.Obrigatorio_simples_exige_o_valor_mesmo_quando_a_tela_nao_envia_e_nao_deixa_apagar` (novo). `CamposDeProdutoTests.Campo_por_grupo_so_aparece_e_so_e_exigido_no_grupo_do_produto`. E2E `cadastros-formulario.e2e.ts` ("produto: campo do formulário na criação e na aba Dados"). |

#### CAM-03: Validação por tipo (número, data, lista, e-mail)
| | |
|---|---|
| **Objetivo** | O servidor recusa valor que não combina com o tipo do campo. |
| **Pré-condições** | Campos de Número inteiro (mínimo 1, máximo 10), Texto simples (máximo 5 caracteres), Data e Lista de opções no mesmo cadastro. |
| **Passos** | 1. No registro, digite `1,5` no inteiro. 2. Digite `11`. 3. Digite 6 caracteres no texto. 4. Digite uma data inválida. 5. Escolha uma opção da lista. |
| **Resultado esperado** | 1: "…aceita apenas números inteiros." 2: "…não pode ser maior que 10." 3: "…deve ter no máximo 5 caracteres." 4: "…precisa de uma data válida." 5: salva. |
| **Cobertura** | INT/unit `ConversorValorCampoTests` (`Numero_inteiro_rejeita_fracao`, `Numero_respeita_minimo_e_maximo`, `Texto_respeita_tamanho_maximo`, `Data_invalida_gera_erro_de_regra`, `Lista_exige_opcao_existente_do_proprio_campo`). Digitação na tela: manual. |

#### CAM-04: Lista de múltipla escolha e Referência
| | |
|---|---|
| **Objetivo** | Criar e preencher os dois tipos de escolha. |
| **Pré-condições** | Admin e vendedor. |
| **Passos** | 1. Em Negócios > Novo, tipo **Lista de múltipla escolha**, opções Site, Feira, Indicação, **Salvar**. 2. Novo campo tipo **Referência a cadastro**, em **Cadastro de referência** escolha Cliente, **Salvar**. 3. Abra um negócio > Editar, marque Site e Indicação, busque e escolha um cliente na referência, **Salvar**. 4. Desmarque tudo e salve. 5. Renomeie uma opção em uso e abra o negócio. |
| **Resultado esperado** | 3: o valor mostra "Site, Indicação" e o nome do cliente. 4: o campo volta a "-". 5: o nome novo aparece nos registros que já usam a opção. Referência a cliente de outra empresa é recusada. |
| **Cobertura** | E2E `campos.e2e.ts` ("admin cria os campos e preenche no negócio", "preenche e limpa a lista de múltipla escolha"). INT `CamposMultiListaReferenciaTests` (`MultiLista_grava_varias_opcoes_valida_e_limpa`, `Renomear_opcao_atualiza_os_nomes_guardados_e_a_formula_ve_a_lista`, `Referencia_exige_o_cadastro_e_aponta_para_registro_da_empresa`, `Referencia_a_usuario_mostra_o_nome_e_recusa_usuario_de_outra_empresa`). Unit `ConversorMultiListaReferenciaTests`. |

#### CAM-05: Campo de anexo
| | |
|---|---|
| **Objetivo** | Enviar, baixar e remover arquivos com as proteções do servidor. |
| **Pré-condições** | Campo **Arquivo (anexo)** em Negócios, com Tamanho máximo 1 MB e Tipos aceitos `pdf, png`. Um PDF, um `.exe` e um PDF acima de 1 MB. |
| **Passos** | 1. No negócio, envie o PDF. 2. Baixe e confira o nome original. 3. Tente o `.exe`. 4. Tente o arquivo grande. 5. Renomeie um executável para `.pdf` e envie. 6. Remova o PDF. |
| **Resultado esperado** | 1 e 2 funcionam. 3, 4 e 5 recusados (extensão não aceita, tamanho, conteúdo não confere com a extensão). 6 remove. Sem limite configurado vale 10 MB. Quem não vê o campo não baixa (403). |
| **Cobertura** | INT `CamposAvancadosTests` (`Anexo_envia_baixa_com_nome_original_e_remove`, `Anexo_bloqueia_executavel_conteudo_falso_tipo_nao_permitido_e_tamanho`, `Anexo_sem_limite_configurado_usa_10_MB`, `Anexo_respeita_permissao_do_campo_para_baixar_e_enviar`, `Anexo_de_um_arquivo_so_substitui_o_anterior`). Unit `ValidadorArquivoTests`. Envio de arquivo pelo navegador: manual (sem e2e). |

#### CAM-06: Vários valores no mesmo campo
| | |
|---|---|
| **Objetivo** | Guardar uma lista de e-mails ou telefones em um campo só. |
| **Pré-condições** | Campo **Email** com **Vários valores** ligado. |
| **Passos** | 1. Digite dois e-mails válidos e um repetido. 2. Digite um e-mail inválido. 3. Tente ligar **Vários valores** em um campo com **Valor único**. |
| **Resultado esperado** | 1: grava dois (o repetido é descartado). 2: recusa citando o item. 3: a tela desliga um dos dois; o servidor recusa a combinação. O limite é 50 itens. |
| **Cobertura** | INT `CamposAvancadosTests` (`Varios_valores_validam_cada_item_removem_repetidos_e_voltam_como_lista`, `Varios_valores_nao_combinam_com_valor_unico_nem_campo_calculado_e_so_valem_para_alguns_tipos`, `Varios_valores_numericos_e_limites_do_campo`). VIT `valoresCampo.spec.ts`. |

#### CAM-07: Listas de opções compartilhadas
| | |
|---|---|
| **Objetivo** | Mudar uma lista e ver todos os campos que a usam mudarem. |
| **Pré-condições** | Admin. |
| **Passos** | 1. Aba **Listas de opções** > **Nova lista de opções** (Nome `Aceite Segmentos`, itens Varejo e Indústria) > Salvar. 2. Crie dois campos **Lista de opções** com **Origem das opções** = Aceite Segmentos. 3. Escolha Varejo em um registro. 4. Edite a lista: renomeie Indústria e remova Varejo (em uso). |
| **Resultado esperado** | Os dois campos mostram os mesmos itens. Varejo fica **Inativo** (não pode ser escolhido de novo; o registro continua mostrando). Nome vazio ou lista sem itens é recusado. |
| **Cobertura** | INT `CamposAvancadosTests` (`Lista_compartilhada_atualiza_todos_os_campos_e_inativa_opcao_em_uso`, `Lista_de_opcoes_valida_nome_e_itens`, `Opcao_de_campo_em_uso_e_inativada_ao_excluir_e_sem_uso_e_apagada`). Tela da lista: manual. |

#### CAM-08: Limitar itens listados (condição e fórmula)
| | |
|---|---|
| **Objetivo** | A referência oferece só os registros que passam no filtro. |
| **Pré-condições** | Campo **Referência a cadastro** (Contato) em Negócios. |
| **Passos** | 1. Em **Configurações avançadas** > **Limitar itens listados**, monte a condição ou a **Fórmula do filtro** `$item.ClienteId == $registro.ClienteId`. 2. Salve. 3. No negócio, abra a busca do campo. 4. Force (pela API) um contato de outro cliente. |
| **Resultado esperado** | 3: só contatos do cliente do negócio. 4: recusado ao gravar. Condição ou fórmula inválida é recusada na configuração. A busca lê até 1.000 candidatos. |
| **Cobertura** | INT `CamposAvancadosTests` (`Filtro_por_formula_do_registro_limita_a_busca_e_e_conferido_ao_gravar`, `Filtro_simples_por_condicao_vale_na_referencia_e_na_lista_e_e_validado_na_configuracao`). |

#### CAM-09: Campo calculado por fórmula
| | |
|---|---|
| **Objetivo** | O valor é calculado pelo sistema e não aceita digitação. |
| **Pré-condições** | Campo **Moeda** "Comissão" com **Cálculo automático** `$registro.Valor * 0.10`. |
| **Passos** | 1. Crie um negócio de R$ 1.000. 2. Veja o campo. 3. Mude o valor para R$ 2.500. 4. Tente gravar 999999 no campo pela API. |
| **Resultado esperado** | 100, depois 250. O campo fica somente leitura. O valor enviado é ignorado. Fórmula com erro de sintaxe ou variável inexistente é recusada em português; laço sem fim é interrompido. Um campo pode usar outro que vem antes na ordem. |
| **Cobertura** | INT `CamposFormulasTests` (`Campo_calculado_e_gravado_ao_criar_e_recalculado_ao_editar`, `Formula_usa_campo_personalizado_e_recalcula_quando_ele_muda`, `Valor_enviado_para_campo_calculado_e_ignorado`). Unit `FormulasTests`. E2E `negocios.e2e.ts` ("campo calculado aparece no detalhe do negócio"). VIT `formulaTexto.spec.ts`. |

#### CAM-10: Regras pelo valor de outro campo
| | |
|---|---|
| **Objetivo** | Esconder, obrigar ou bloquear um campo conforme outro. |
| **Pré-condições** | Dois campos de Negócios: "Tipo" (lista com Novo e Renovação) e "Contrato" (texto). |
| **Passos** | 1. Edite "Contrato" > seção **Regras pelo valor de outro campo**. 2. Quando [Tipo] [igual a] [Renovação] então **Esconder**. Adicione. 3. No negócio, escolha Renovação. 4. Adicione outra regra "então tornar obrigatório" com Novo e tente salvar vazio. 5. Remova uma regra pelo X. |
| **Resultado esperado** | 3: o campo some. 4: com Novo, recusa `Preencha o campo "Contrato"`. 5: a regra deixa de valer. Regra inválida é recusada. |
| **Cobertura** | E2E `regras-checklist.e2e.ts` ("regra criada na tela esconde o campo no negócio conforme o valor do outro"). INT `RegrasCampoTests` (`Esconder_e_mostrar_seguem_o_valor_do_campo_de_origem`, `Tornar_obrigatorio_e_exigido_ao_gravar_so_quando_a_condicao_vale`, `Tornar_opcional_levanta_o_obrigatorio_fixo_e_tornar_somente_leitura_bloqueia`, `Regra_por_formula_e_regra_apagada_deixa_de_valer`, `Regra_invalida_e_recusada`). |

#### CAM-11: Obrigar, ocultar e bloquear por fórmula
| | |
|---|---|
| **Objetivo** | Aplicar regras em campos do sistema e personalizados com fórmula. |
| **Pré-condições** | Campo "Justificativa" com "Tornar obrigatório quando…" `$registro.Valor > 10000`. |
| **Passos** | 1. Negócio de R$ 10.000,01: salve a justificativa vazia. 2. Negócio de R$ 1.000: salve vazia. 3. No negócio grande, mude o Valor para 9.000 no formulário (sem salvar) e observe o campo. 4. Configure "Bloquear a edição quando…" `$status.Nome === 'Ganho'` e tente editar um negócio ganho. |
| **Resultado esperado** | 1: recusa. 2: salva. 3: o campo deixa de ser obrigatório já na tela (estado em edição). 4: recusa "…está bloqueado para edição neste registro." Regra em campo do sistema (por exemplo, Valor) vale no PATCH. No cadastro de um registro novo, as fórmulas condicionais só passam a valer depois de salvo (limite conhecido). |
| **Cobertura** | INT `CamposFormulasTests` (`Obrigatorio_por_condicao_aparece_no_estado_e_e_exigido_ao_gravar`, `Estado_em_edicao_considera_valores_ainda_nao_salvos`, `Ocultar_quando_reage_ao_campo_personalizado`, `Campo_bloqueado_por_condicao_recusa_alteracao`, `Campo_nativo_bloqueado_por_regra_recusa_patch`, `Campo_nativo_obrigatorio_por_regra_exige_valor_ao_salvar`). |

#### CAM-12: Permissão por campo (ver, editar, obrigatório)
| | |
|---|---|
| **Objetivo** | Restringir um campo a usuários, equipes ou perfis. |
| **Pré-condições** | Campo "Margem interna" em Negócios. Admin e uma vendedora. |
| **Passos** | 1. Edite o campo > **Configurações de visualização** > **Quem pode ver** > "Só usuários, equipes ou perfis escolhidos" e marque só a vendedora A. 2. **Configurações de obrigatoriedade** > **Obrigatório para** > a mesma vendedora. 3. **Salvar**. 4. Entre como outra vendedora e abra um negócio. 5. Entre como a vendedora A e tente salvar sem o campo. |
| **Resultado esperado** | 4: o campo não aparece e gravar nele dá 403. 5: recusa `Preencha o campo "Margem interna"`, só para ela. Em **Quem pode editar**, quem está fora da lista vê o campo bloqueado. Nos campos do sistema valem editar e obrigatório. Lista vazia vale para todos. IDs inexistentes na configuração são recusados. |
| **Cobertura** | E2E `permissao-campos.e2e.ts` (ambos os testes). INT `PermissaoPorCampoTests` (`Visivel_para_equipe_esconde_o_valor_de_quem_esta_fora_e_recusa_gravacao`, `Editavel_por_perfil_bloqueia_os_outros_e_o_estado_mostra_o_bloqueio`, `Obrigatorio_para_usuario_vale_so_para_ele_mesmo_quando_o_campo_nao_vem_no_corpo`, `Campo_do_sistema_editavel_por_recusa_alteracao_de_quem_nao_esta_na_lista`, `Campo_do_sistema_obrigatorio_vale_ao_criar_para_quem_esta_na_lista`, `Cadastro_do_campo_valida_as_listas`). |

#### CAM-13: Duração, Cor e Data relativa
| | |
|---|---|
| **Objetivo** | Tipos especiais gravam, validam e entram em fórmulas e metas. |
| **Pré-condições** | Um campo de cada tipo em Clientes ou Negócios. |
| **Passos** | 1. Em Duração digite `1h30`, depois `abc`. 2. Em Cor digite `#a1b2c3`, depois `azul`. 3. Crie **Data relativa** "30 dias a partir da Criação do registro". 4. Em outra data relativa, use "A partir de" um campo de data e mude essa data. |
| **Resultado esperado** | 1: guarda 90 minutos; `abc` é recusado ("…precisa de uma duração válida (ex.: 1h30 ou 90 minutos)"). 2: guarda `#A1B2C3`; `azul` recusado. 3 e 4: valor calculado, somente leitura, acompanha a mudança. Duração soma e tira média em metas, em minutos. Base inexistente ou unidade desconhecida é recusada na configuração. |
| **Cobertura** | INT `CamposRarosIntegracaoTests` (`Duracao_guarda_minutos_valida_no_servidor_e_chega_nas_formulas`, `Duracao_entra_na_soma_e_na_media_de_metas_em_minutos_e_aparece_no_catalogo`, `Cor_aceita_RRGGBB_normaliza_e_recusa_o_resto`, `Data_relativa_a_partir_da_criacao_e_calculada_somente_leitura`, `Data_relativa_de_outro_campo_de_data_acompanha_a_mudanca_e_confere_a_configuracao`, `Importacao_aceita_duracao_e_cor_e_avisa_dos_campos_que_ficam_de_fora`). Unit `CamposRarosTests`. VIT `camposRaros.spec.ts`. |

#### CAM-14: Consentimento e Assinatura
| | |
|---|---|
| **Objetivo** | Registrar aceite de termo e assinatura desenhada com rastro. |
| **Pré-condições** | Campo **Consentimento (aceite de termo)** com "Texto do termo" preenchido, e campo **Assinatura (desenho)**, ambos em Clientes (pessoa física). |
| **Passos** | 1. Ao criar o campo de consentimento, deixe o Texto do termo vazio e salve. 2. Com o texto preenchido, marque o aceite no cliente. 3. Tente desmarcar. 4. Desenhe a assinatura e salve. 5. Tente enviar um arquivo que não é PNG como assinatura (pela API). |
| **Resultado esperado** | 1: recusa, o texto do termo é obrigatório. 2: grava quem aceitou, quando e a versão do termo. 3: recusa "…já foi dado. Para desfazer, use a revogação" (a revogação fica no histórico). 4: guarda o desenho com data e usuário. 5: recusado. Obrigatório exige o aceite ou a assinatura. |
| **Cobertura** | INT `CamposRarosIntegracaoTests` (`Consentimento_registra_quem_marcou_e_so_desfaz_com_revogacao`, `Consentimento_exige_o_texto_do_termo_e_obrigatorio_exige_o_aceite`, `Assinatura_guarda_o_desenho_com_data_e_quem_assinou_e_confere_o_png`). Unit `CamposRarosTests.Assinatura_aceita_png_e_recusa_outros_conteudos`. Desenhar na tela: manual. |

#### CAM-15: Título do campo em en-US e es
| | |
|---|---|
| **Objetivo** | Formulários e documentos mostram o título no idioma da conta, com o português como reserva. |
| **Pré-condições** | Campo com **Título em inglês (en-US)** `Plate` e sem espanhol. Conta com idioma en-US (Configurações > Dados da empresa, campo Idioma). |
| **Passos** | 1. Abra o formulário do registro. 2. Mude o idioma da conta para es. 3. Gere um documento com o campo. |
| **Resultado esperado** | 1: "Plate". 2: sem tradução para es, volta ao título em português. 3: o documento usa o mesmo critério e o catálogo de campos do editor traz o nome alternativo. Título traduzido acima de 500 caracteres é recusado. |
| **Cobertura** | INT `CamposRarosIntegracaoTests` (`Documento_expoe_cada_tipo_e_o_titulo_traduzido_como_nome_alternativo`, `Titulo_traduzido_vale_no_catalogo_e_no_documento_com_o_portugues_como_reserva`, `Titulo_em_outro_idioma_tem_limite`). Unit `CamposRarosTests.Titulo_traduzido_com_o_portugues_como_reserva`. VIT `idiomaConta.spec.ts`. Troca de idioma na tela: manual. |

#### CAM-16: Campos de usuário e de equipe
| | |
|---|---|
| **Objetivo** | Campos personalizados também em usuários e equipes. |
| **Pré-condições** | Admin. |
| **Passos** | 1. Em Campos, card **Usuários**, crie "Matrícula" (texto). 2. Em Configurações > Tabela de usuários, edite um usuário e preencha. 3. Repita em **Equipes**. 4. Como vendedor, tente ler o campo de outro usuário. |
| **Resultado esperado** | O valor grava, volta na leitura e entra em fórmulas e documentos. O acesso segue a permissão do campo e do cadastro. |
| **Cobertura** | INT `CamposRarosIntegracaoTests` (`Campos_personalizados_de_usuario_e_equipe_gravam_leem_calculam_e_respeitam_o_acesso`, `Campo_de_usuario_aparece_na_lista_de_campos_da_entidade`). |

#### CAM-17: Texto informativo, interruptor e acesso à configuração
| | |
|---|---|
| **Objetivo** | A dica e o interruptor funcionam, e só quem administra cria campos. |
| **Pré-condições** | Admin e vendedor. |
| **Passos** | 1. Crie um campo com **Texto informativo do campo** `Informe o código do fabricante`. 2. Crie um campo **Checkbox** e ligue **Exibir como interruptor**. 3. Abra o registro e veja os dois. 4. Como vendedor, abra Configurações > Campos e formulários. |
| **Resultado esperado** | A dica aparece abaixo do campo. O interruptor aparece no lugar da caixa de seleção (e só vale em Checkbox). O vendedor não tem o menu de configurações e a API recusa criar ou alterar campo (403). |
| **Cobertura** | INT `AceiteCamposTests.Campo_guarda_o_texto_informativo_e_so_o_administrador_cria_campos` (novo); `CamposMascaraUnicoTests.Valor_unico_nao_vale_em_tipo_sem_comparacao_e_interruptor_so_no_booleano`. E2E `configuracoes.e2e.ts` ("não vê o menu de configurações e não entra pela URL"). Aparência da dica na tela: manual. |

#### CAM-18: Checklist com campos
| | |
|---|---|
| **Objetivo** | Um item do checklist da etapa conclui sozinho quando o campo é preenchido. |
| **Pré-condições** | Funil com checklist na etapa 1 (Configurações > Funis). Campo "Origem do lead" em Negócios. |
| **Passos** | 1. No checklist da etapa, adicione um item **obrigatório** e ligue-o ao campo "Origem do lead". 2. Abra um negócio nessa etapa e tente avançar. 3. Preencha o campo e salve. 4. Avance. |
| **Resultado esperado** | 2: recusa por item obrigatório pendente. 3: o item fica concluído sozinho. 4: avança. Só campo do negócio pode ser ligado. |
| **Cobertura** | E2E `regras-checklist.e2e.ts` ("item do checklist ligado a campo: configurado no funil, conclui ao preencher e libera a etapa"). INT `ChecklistCamposTests` (`Item_ligado_a_campo_conclui_ao_preencher_e_bloqueia_avancar_ate_la`, `Campo_do_item_precisa_ser_do_negocio`). |

#### CAM-19: LGPD, exportar e anonimizar
| | |
|---|---|
| **Objetivo** | Atender o pedido de um titular de dados. |
| **Pré-condições** | Admin. Cliente **pessoa física** com um campo marcado como **Dado pessoal (LGPD)**, um consentimento e uma assinatura preenchidos. |
| **Passos** | 1. Abra o cliente e clique em **Exportar dados pessoais**. 2. Clique em **CSV**. 3. Como vendedor, tente a exportação (API). 4. Clique em **Anonimizar**. 5. Digite um nome errado. 6. Digite o nome do cliente e clique em **Anonimizar definitivamente**. 7. Abra o Registro de alterações. |
| **Resultado esperado** | 1 e 2: arquivo só com os campos marcados, consentimentos e histórico. 3: recusado (só administrador). 5: o botão fica desabilitado. 6: "Dados anonimizados."; valores marcados trocados por marcador, assinatura e anexos marcados apagados, histórico limpo, sem volta. 7: o valor antigo de campo marcado só aparece para administrador. Cliente pessoa jurídica não tem os botões. Contato tem. |
| **Cobertura** | INT `LgpdTests` (`Exportar_traz_so_os_campos_marcados_consentimentos_e_historico_e_so_para_administrador`, `Cliente_pessoa_juridica_nao_tem_exportar_nem_anonimizar_e_contato_tem`, `Anonimizar_exige_administrador_e_confirmacao_forte`, `Anonimizar_troca_os_valores_marcados_apaga_assinatura_limpa_a_auditoria_e_nao_tem_volta`, `Anonimizar_contato_troca_os_campos_marcados_do_contato`, `Auditoria_mostra_o_valor_antigo_so_ao_administrador_nos_campos_marcados`). Unit `CamposRarosTests` (`Auditoria_troca_os_valores_marcados_nos_tres_formatos`, `Exportacao_csv_escapa_e_protege_contra_formula`). Fluxo da tela: manual. |

### Formulários de cadastro

#### CAM-20: Montar um formulário de cadastro
| | |
|---|---|
| **Objetivo** | Criar formulário com seção, rótulo, dica, largura e obrigatório e usá-lo nas telas. |
| **Pré-condições** | Admin. |
| **Passos** | 1. Aba **Formulários** > `+` (Novo formulário). Nome `Aceite Clientes`, Entidade Cliente, **Criar**. 2. **Nova seção**: Nome da seção `Dados legais`, Colunas 3, **Salvar**. 3. **Adicionar campo**: Campo Nome, Rótulo `Razão social`, Dica `Use o nome do CNPJ`, Seção Dados legais, Largura 2, Obrigatório ligado, **Salvar**. 4. Clique em **Usar nas telas**. 5. Abra Clientes > Novo cliente. 6. Tente repetir o nome de um formulário já existente da mesma entidade. |
| **Resultado esperado** | 4: o formulário passa a "em uso" e o anterior vai para "Não usados nas telas". 5: a tela mostra a seção, o rótulo, a dica e a largura. Campo obrigatório no formulário é conferido pela tela antes de gravar. 6: recusa (nome repetido na mesma entidade). Em outra entidade o mesmo nome é aceito. |
| **Cobertura** | INT `AceiteCamposTests.Formulario_de_cadastro_guarda_secao_largura_dica_e_obrigatorio_e_so_o_administrador_cria` (novo); `FormulariosTests` (`Marcar_um_formulario_como_padrao_desmarca_o_anterior_da_mesma_entidade`, `Nome_repetido_na_mesma_entidade_e_recusado`, `Empresa_nova_ganha_o_formulario_de_propostas`, `Empresa_nova_ganha_os_formularios_de_negocio`). E2E `cadastros-formulario.e2e.ts` (contato, produto, atividade, proposta). A montagem pela tela do formulário: manual. **Limite:** o obrigatório marcado no formulário (e não no campo) é conferido só na tela para cliente, contato, produto e atividade. O servidor o exige para o formulário do modelo de proposta e para formulários externos. |

#### CAM-21: Seção com "Visível para"
| | |
|---|---|
| **Objetivo** | Esconder uma seção inteira de quem não deve ver. |
| **Pré-condições** | Formulário de Negócio com a seção "Margens" contendo o campo "Margem interna". Vendedora A e vendedora B. |
| **Passos** | 1. Edite a seção, em **Visível para** escolha só a vendedora A, **Salvar**. 2. Entre como a vendedora B e abra um negócio. 3. Tente ler e gravar o valor pela API. 4. Entre como admin. |
| **Resultado esperado** | 2: seção e campos somem. 3: valor não vem na leitura e a gravação dá 403, inclusive anexos da seção. 4: administrador sempre vê. Usuário, equipe ou perfil inexistente é recusado. |
| **Cobertura** | INT `CamposAvancadosTests` (`Secao_com_visivel_para_esconde_secao_campos_e_valores_exclusivos_de_quem_nao_pode_ver`, `Secao_valida_os_ids_de_visivel_para`). Tela do editor: manual. |

#### CAM-22: Formulário do funil e formulário rápido
| | |
|---|---|
| **Objetivo** | Cada funil pede os campos certos ao criar e ao editar o negócio. |
| **Pré-condições** | Funil com formulário rápido (campo Previsão de fechamento obrigatório) e formulário completo (seção "Dados comerciais"). |
| **Passos** | 1. Configurações > Funis > funil > **Formulário rápido (novo negócio)** e **Formulário do negócio** > **Salvar**. 2. Em Negócios, selecione o funil e **Novo negócio**. 3. Preencha título e cliente e clique em **Criar** sem a previsão. 4. Preencha a previsão e crie. 5. Abra o negócio, aba Dados. 6. Tente excluir o formulário em uso (aba Formulários). |
| **Resultado esperado** | 3: "Preencha Previsão de fechamento." 4: "Negócio criado." 5: a seção "Dados comerciais" e os campos seguem o formulário do funil; campo posicionado pelo formulário não se repete em "Campos personalizados". 6: recusa "Este formulário está em uso no funil…". Formulário de outra entidade no funil é recusado. |
| **Cobertura** | E2E `formularios.e2e.ts` (ambos os testes). INT `FormulariosTests` (`Funil_escolhe_formularios_de_negocio_e_eles_ficam_protegidos`, `Vendedor_le_o_formulario_do_funil`). |

### Formulários externos

#### CAM-23: Criar e configurar o formulário externo
| | |
|---|---|
| **Objetivo** | Publicar um formulário com os campos, o destino e o responsável certos. |
| **Pré-condições** | Admin. Um campo personalizado de Negócios obrigatório (ex.: "Pedido"). Uma etiqueta "Site". |
| **Passos** | 1. Configurações > Formulários externos > **Novo formulário**. 2. Nome (uso interno) `Aceite Contato do site`. 3. Em **Campos**, mude o rótulo do nome para `Nome da empresa`, use **Adicionar campo** para incluir Contato: Nome e Contato: E-mail. 4. Tente **Salvar** sem o campo obrigatório "Pedido". 5. Adicione "Pedido" e escolha Funil, Etapa, Responsável **Um usuário fixo**, Etiqueta Site. 6. **Salvar**. 7. Reabra pelo ícone de editar e remova o campo Contato: E-mail. |
| **Resultado esperado** | 4: recusa citando o campo "Pedido". 6: "Formulário criado. Copie o link para divulgar." 7: "Formulário atualizado." Sem funil, etapa ou responsável, a tela avisa. Contato sem nome é recusado. Etapa de outro funil é recusada. Vendedor e anônimo não administram (403 e 401); a empresa B não vê o formulário. |
| **Cobertura** | E2E `aceite-campos.e2e.ts` "admin cria o formulário, o visitante envia, o envio aparece e desativar fecha o link" (novo; passos 1, 2, 3 parcial e 6). INT `FormulariosExternosTests` (`Cadastro_gera_token_aleatorio_e_lista_campos_disponiveis`, `Cadastro_valida_campos_funil_e_responsavel`, `Admin_edita_ativa_desativa_e_exclui`, `Usuario_sem_permissao_e_anonimo_nao_administram_formularios`). VIT `formularioExterno.spec.ts`. |

#### CAM-24: O visitante preenche e envia
| | |
|---|---|
| **Objetivo** | O envio público cria cliente, contato e negócio com todos os dados. |
| **Pré-condições** | Formulário do CAM-23 ativo. Janela anônima do navegador. |
| **Passos** | 1. Copie o link pelo botão **Copiar link** e abra na janela anônima. 2. Clique em **Enviar** sem preencher. 3. Preencha Nome da empresa, Contato: Nome, Contato: E-mail e Pedido. 4. **Enviar**. 5. Como admin, abra o cliente e o negócio criados. |
| **Resultado esperado** | 2: lista `Preencha o campo "Nome da empresa".` 4: tela "Enviado" com a mensagem de agradecimento. 5: cliente com origem "Formulário externo: Aceite Contato do site", contato, negócio no funil e etapa escolhidos, responsável escolhido, etiqueta aplicada, valores dos campos personalizados e a nota "Formulário externo: …" com as respostas. As automações de criação de cliente e negócio disparam. A página mostra a marca da empresa e não expõe ids internos. |
| **Cobertura** | E2E `aceite-campos.e2e.ts` (novo; passos 1 a 4 e a conferência de cliente e negócio pela API). INT `FormulariosExternosTests` (`Pagina_publica_traz_campos_logo_e_nao_expoe_ids_internos`, `Envio_cria_cliente_contato_negocio_com_valores_etiqueta_e_nota`, `Servidor_valida_obrigatorio_e_tipos_e_nao_grava_nada`, `Envio_dispara_automacoes_de_criado_de_cliente_e_negocio`). |

#### CAM-25: Cliente ou contato já existente
| | |
|---|---|
| **Objetivo** | Escolher entre reaproveitar ou criar novo. |
| **Pré-condições** | Cliente já cadastrado com CNPJ ou o contato com e-mail. Formulário com esses campos. |
| **Passos** | 1. Com "Se o cliente ou contato já existir" = **Usar o existente (CNPJ ou e-mail)**, envie com o mesmo CNPJ. 2. Mude para **Criar novo mesmo assim** e envie de novo. 3. Abra **Envios**. |
| **Resultado esperado** | 1: o negócio nasce no cliente existente (o cliente não é atualizado). 2: cria um cliente novo. 3: cada envio mostra "(novo)" ou "(já existia)". |
| **Cobertura** | INT `FormulariosExternosTests.Duplicado_reaproveita_cliente_e_contato_ou_cria_novo_conforme_a_configuracao`. E2E novo cobre só o "(novo)". |

#### CAM-26: Responsável fixo e rodízio
| | |
|---|---|
| **Objetivo** | Distribuir os negócios dos envios. |
| **Pré-condições** | Formulário com Responsável fixo; segundo formulário com **Rodízio entre usuários** (dois usuários marcados). |
| **Passos** | 1. Envie o formulário fixo duas vezes. 2. Envie o do rodízio quatro vezes. 3. Confira o responsável dos negócios. |
| **Resultado esperado** | 1: sempre o usuário fixo. 2: alterna entre os dois. Rodízio sem usuário marcado é recusado ("Escolha os usuários do rodízio."). |
| **Cobertura** | INT `FormulariosExternosTests.Rodizio_alterna_os_responsaveis`; `Envio_cria_cliente_contato_negocio_com_valores_etiqueta_e_nota` (responsável fixo). VIT `formularioExterno.spec.ts`. |

#### CAM-27: Mensagem de agradecimento e redirecionamento
| | |
|---|---|
| **Objetivo** | Controlar o que o visitante vê depois de enviar. |
| **Pré-condições** | Admin. |
| **Passos** | 1. Em **Redirecionar para** digite `ftp://exemplo.com` e salve. 2. Digite `https://www.seusite.com.br/obrigado` e salve. 3. Envie o formulário público. 4. Apague o endereço e a mensagem, salve e envie de novo. |
| **Resultado esperado** | 1: "O endereço de redirecionamento precisa começar com http:// ou https://." 3: o visitante vai para o endereço (dentro de iframe, leva a janela inteira). 4: aparece "Recebemos suas informações. Obrigado!". Endereço que começa com `javascript:` é barrado pela proteção da API (400). |
| **Cobertura** | INT `AceiteCamposTests.Formulario_externo_valida_o_redirecionamento_e_devolve_agradecimento_e_endereco_no_envio` (novo). VIT `formularioExterno.spec.ts` (`aceita só http e https`). E2E: a mensagem de agradecimento (aceite-campos, novo). O redirecionamento do navegador: manual (sai do domínio). |

#### CAM-28: Proteções (honeypot, limite, tudo ou nada)
| | |
|---|---|
| **Objetivo** | Impedir robôs, abuso e dados pela metade. |
| **Pré-condições** | Formulário ativo. Acesso técnico para chamar a API pública. |
| **Passos** | 1. Envie com o campo escondido `website` preenchido. 2. Envie 11 vezes seguidas do mesmo IP no mesmo formulário. 3. Provoque falha de gravação (técnico). |
| **Resultado esperado** | 1: resposta de sucesso sem gravar nada. 2: a 11ª recebe 429 "Muitos envios em pouco tempo. Tente novamente em alguns minutos." e a página mostra o aviso. 3: nada é gravado (transação). Corpo acima de 128 KB é recusado. |
| **Cobertura** | INT `FormulariosExternosTests` (`Honeypot_preenchido_responde_sucesso_sem_gravar`, `Limite_de_envios_por_ip_e_formulario`, `Falha_na_gravacao_desfaz_tudo_na_transacao`). Aviso do 429 na página: manual. |

#### CAM-29: Link, iframe, envios e desativação
| | |
|---|---|
| **Objetivo** | Divulgar, acompanhar e encerrar o formulário. |
| **Pré-condições** | Formulário com ao menos um envio. |
| **Passos** | 1. No cartão, clique em **Copiar iframe** e cole numa página de teste. 2. Clique em **Envios**. 3. Desligue o interruptor "Formulário … ativo". 4. Abra o link. 5. Religue e abra. 6. Clique no ícone Excluir e confirme em **Excluir**. 7. Abra o link. |
| **Resultado esperado** | 1: "Código para incorporar copiado."; o iframe mostra o formulário. 2: tabela Data, Cliente, Negócio com links. 3: "Formulário desativado. O link não abre mais." 4: "Formulário não encontrado". 5: abre. 6: "Formulário excluído."; clientes e negócios já criados continuam. 7: "Formulário não encontrado". |
| **Cobertura** | E2E `aceite-campos.e2e.ts` (novo; passos 2, 3 e 4). INT `FormulariosExternosTests.Admin_edita_ativa_desativa_e_exclui`. VIT `formularioExterno.spec.ts` (`monta o iframe e protege o título`, `usa o endereço configurado e tira a barra final`). O iframe em página externa: manual (depende da hospedagem). |

### Produtos

#### CAM-30: Cadastrar e editar um produto
| | |
|---|---|
| **Objetivo** | Criar e ajustar um produto com preço, custo e unidade. |
| **Pré-condições** | Admin. |
| **Passos** | 1. Menu Produtos > **Novo produto**. 2. Clique em **Criar e abrir** sem nome. 3. Nome `Aceite Licença Pro`, Código `ACE-1`, Preço base: digite `125050`, Unidade **Licença**. 4. **Criar e abrir**. 5. Na aba Dados, Unidade **Outra…** e `pacote`, Preço de custo `12000`, Categoria **Serviço**. 6. **Salvar**. |
| **Resultado esperado** | 2: "Informe o nome do produto." 3: o campo mostra R$ 1.250,50 (os dígitos entram pelos centavos). 4: "Produto criado." e abre o detalhe. 6: "Produto salvo."; custo R$ 120,00, unidade `pacote`. A lista mostra Código, Nome, Família, Grupo, Preço, Disponível, Status. |
| **Cobertura** | E2E `produtos.e2e.ts` (`cria pelo modal com nome, código e preço`, `modal exige nome`, `edita os dados no detalhe`). VIT `CampoMoeda.spec.ts`, `tiposProduto.spec.ts` (novo). INT `AceiteCamposTests.Produto_familia_e_grupo_criam_editam_filtram_e_somem_ao_excluir` (novo). **Limite:** o servidor não confere nome vazio nem preço negativo; isso é conferido só na tela (ver seção 7). |

#### CAM-31: Famílias e grupos de produto
| | |
|---|---|
| **Objetivo** | Classificar produtos. |
| **Pré-condições** | Admin. |
| **Passos** | 1. Configurações > Opções pré-cadastradas > **Famílias de produto** > **Nova Família de produto**, Nome `Aceite Software`, **Salvar**. 2. **Grupos de produto** > **Novo Grupo de produto**, Nome `Aceite Licenças`, Família `Aceite Software`, **Salvar**. 3. Abra um produto > Dados, escolha Família e Grupo, **Salvar**. 4. Volte a Famílias de produto e tente excluir `Aceite Software`. 5. Exclua o grupo e depois a família. |
| **Resultado esperado** | 1: "Família de produto criada." 2: "Grupo de produto criado." 3: "Produto salvo." O select de Grupo só lista grupos da família escolhida. 4: recusa "Esta família tem grupos ativos. Exclua ou mova os grupos antes." 5: "…excluído." e o item some das telas. Vendedor não cria nem edita (403) e a empresa B não vê. |
| **Cobertura** | E2E `aceite-campos.e2e.ts` "cria família e grupo nas configurações, classifica o produto e a família com grupo não é excluída" (novo). INT `AceiteCamposTests.Produto_familia_e_grupo_criam_editam_filtram_e_somem_ao_excluir` (novo). |

#### CAM-32: Listas de preço
| | |
|---|---|
| **Objetivo** | Ter preços por lista, com padrão e vigência. |
| **Pré-condições** | Admin. Dois produtos. |
| **Passos** | 1. Menu Produtos > aba Listas de preço (ou Configurações > Propostas e vendas > Listas de preço) > **Nova lista**. Nome `Aceite Atacado`, marque **Lista padrão (desmarca a anterior)**, **Salvar**. 2. Busque um produto, informe o preço e **Adicionar**. 3. Tente adicionar o mesmo produto. 4. Informe vigência com fim antes do início. 5. **Copiar preços base**, sem e com **Sobrescrever preços já existentes na lista**. 6. No produto, aba Preços, mude o preço da lista. 7. Adicione o produto a um negócio. |
| **Resultado esperado** | 1: "Lista criada." Só uma lista padrão. 3: recusa (produto repetido). 4: recusa (vigência invertida). Preço negativo é recusado. 5: "Preços copiados: N novos, N atualizados, N ignorados." 6: "Preço atualizado." 7: o preço sugerido é o da lista padrão enquanto vigente. Vendedor consulta, não cria (403). |
| **Cobertura** | INT `ListasPrecoTests` (`Lista_padrao_e_unica_e_sugere_o_preco_no_negocio_enquanto_vigente`, `Item_repetido_preco_negativo_e_vigencia_invertida_sao_recusados`, `Copiar_precos_base_cria_os_que_faltam_e_so_sobrescreve_quando_pedido`, `Vendedor_consulta_mas_nao_cria_lista`). E2E `produtos.e2e.ts` (`lista de preço: cria, adiciona produto e ajusta o preço`, `preço por lista na aba Preços do produto`), `visoes-precos.e2e.ts` (`listas de preço ficam em Configurações`). |

#### CAM-33: Kits de produto
| | |
|---|---|
| **Objetivo** | Vender um conjunto de produtos com escolha de partes. |
| **Pré-condições** | Kit já montado pela equipe técnica (a estrutura não tem tela): grupo "Cor (escolha uma)" com 2 partes, uma parte fixa e uma opcional; ver exemplo na seção 7. |
| **Passos** | 1. No negócio, aba Produtos, busque o kit e adicione. 2. Na janela de escolha, marque uma cor e confirme. 3. Tente confirmar sem escolher cor. 4. Use **Trocar as partes** no item. 5. Marque o kit com "preço pelas partes" e repare no total. 6. Gere a proposta e o documento. |
| **Resultado esperado** | A janela mostra "Itens do kit" e "Cor (escolha uma)". 3: recusa "Escolha uma parte do grupo "Cor"." Com preço pelas partes aparece "O preço do kit é a soma das partes escolhidas." A proposta guarda as partes, mostra no documento e copia nas revisões. Estrutura com ciclo, grupo "apenas um" com menos de 2 partes, produto inexistente ou quantidade zero são recusados (422). Vendedor não edita a estrutura. |
| **Cobertura** | INT `KitsProdutoTests` (`Detalhe_do_kit_traz_grupos_e_partes`, `Negocio_exige_escolha_do_grupo_apenas_um_e_guarda_as_partes`, `Kit_sem_escolha_a_fazer_usa_o_padrao_no_post_comum`, `Preco_do_kit_pode_ser_a_soma_das_partes_com_lista_de_preco`, `Proposta_guarda_as_partes_mostra_no_documento_e_copia_na_revisao`, `Kit_que_contem_a_si_mesmo_direta_ou_indiretamente_e_recusado`, `Estrutura_invalida_do_kit_da_422`, `Vendedor_nao_edita_a_estrutura_do_kit`, `Item_que_nao_e_kit_recusa_escolha_de_partes`). VIT `kitProduto.spec.ts`. A janela de escolha na tela: manual (sem e2e). |

#### CAM-34: Campos de produto por grupo, referência limitada e filtro
| | |
|---|---|
| **Objetivo** | Campos que valem só para certos grupos e filtros de produto. |
| **Pré-condições** | Dois grupos (A e B) com um produto cada. |
| **Passos** | 1. Em Campos > **Produtos** crie "Voltagem" (texto, **Obrigatório**) com **Vale para os grupos** = A. 2. Abra o produto do grupo B e salve. 3. Abra o do grupo A e salve sem a voltagem. 4. Crie um campo **Referência a cadastro** (Produto) em Negócios limitado aos grupos A. 5. No negócio, busque produtos pelo campo. 6. Crie um campo Lista de produto com **Usar como filtro de produto** e use-o na lista de Produtos. |
| **Resultado esperado** | 2: salva sem o campo. 3: recusa `Preencha o campo "Voltagem"`. Gravar valor em produto de outro grupo: "…não vale para o grupo deste produto." 5: só produtos do grupo A; escolher outro é recusado. 6: a lista filtra pelo valor escolhido. Campo do sistema não aceita grupos; grupo inexistente é recusado; filtro só em tipos que comparam (anexo não). Filtro malformado: 422. |
| **Cobertura** | INT `CamposDeProdutoTests` (`Campo_por_grupo_so_aparece_e_so_e_exigido_no_grupo_do_produto`, `Vale_para_os_grupos_confere_grupo_existente_e_so_vale_em_produto`, `Referencia_a_produto_limitada_a_grupos_recusa_e_nao_oferece_os_de_fora`, `Campo_marcado_como_filtro_filtra_a_busca_de_produtos`, `Filtro_de_produto_so_vale_em_campo_de_produto_de_tipo_filtravel`). E2E `cadastros-formulario.e2e.ts` ("produto: campo do formulário na criação e na aba Dados"). A lista de filtros na tela: manual. |

#### CAM-35: Produtos no negócio
| | |
|---|---|
| **Objetivo** | Adicionar itens e ver o valor do negócio. |
| **Pré-condições** | Produto de R$ 250. Negócio aberto. |
| **Passos** | 1. Aba Produtos do negócio, busque e adicione o produto. 2. Mude a quantidade para 2 e o desconto para 10%. 3. Tente quantidade negativa. 4. Clique em **Usar soma como valor do negócio**. 5. Em funil que exige produtos, tente ganhar sem itens. 6. Como outro vendedor, tente mexer nos itens deste negócio. |
| **Resultado esperado** | O item usa nome e preço do produto e calcula o total (R$ 450). 3: recusa (422). 4: o valor do negócio passa a ser a soma. 5: recusa até haver item. 6: negado. Vendedor vê produtos, mas não cadastra. |
| **Cobertura** | INT `ProdutosFunisTests` (`Item_usa_nome_e_preco_do_produto_e_calcula_o_total`, `Item_invalido_da_422`, `Valor_do_negocio_pela_soma_dos_itens`, `Funil_que_exige_produtos_ganha_depois_de_ter_item`, `Item_em_negocio_de_outro_vendedor_e_negado`, `Vendedor_ve_produtos_mas_nao_cadastra`). Tela de itens: manual (sem e2e). |

## 5. Matriz de cobertura

Marcação: **X** = coberto; **P** = parcial (a regra do servidor ou parte do fluxo); **M** = manual.

| Cenário | Integração | Vitest | E2E | Manual |
|---|---|---|---|---|
| CAM-01 Máscara e valor único | X | X | P (novo) | P |
| CAM-02 Obrigatório simples | X (novo) | | P | |
| CAM-03 Validação por tipo | X | | | P |
| CAM-04 MultiLista e Referência | X | X | X | |
| CAM-05 Anexo | X | | | P |
| CAM-06 Vários valores | X | X | | |
| CAM-07 Listas compartilhadas | X | | | P |
| CAM-08 Limitar itens | X | | | P |
| CAM-09 Fórmula calculada | X | X | X | |
| CAM-10 Regras de campo | X | | X | |
| CAM-11 Fórmulas de obrigar e bloquear | X | | | |
| CAM-12 Permissão por campo | X | | X | |
| CAM-13 Duração, Cor, Data relativa | X | X | | |
| CAM-14 Consentimento e Assinatura | X | | | P |
| CAM-15 Título en-US e es | X | X | | P |
| CAM-16 Usuário e equipe | X | | | |
| CAM-17 Dica, interruptor, acesso | X (novo) | | P | P |
| CAM-18 Checklist com campos | X | | X | |
| CAM-19 LGPD | X | | | P |
| CAM-20 Formulário de cadastro | X (novo) | | P | P |
| CAM-21 Seção "Visível para" | X | | | P |
| CAM-22 Formulário do funil e rápido | X | | X | |
| CAM-23 Criar formulário externo | X | X | X (novo) | |
| CAM-24 Envio público | X | | X (novo) | |
| CAM-25 Cliente existente | X | | P | |
| CAM-26 Responsável e rodízio | X | X | | |
| CAM-27 Agradecimento e redirecionamento | X (novo) | X | P (novo) | P |
| CAM-28 Proteções | X | | | P |
| CAM-29 Link, iframe, envios, desativar | X | X | X (novo) | P |
| CAM-30 Cadastro de produto | X (novo) | X (novo) | X | |
| CAM-31 Famílias e grupos | X (novo) | | X (novo) | |
| CAM-32 Listas de preço | X | | X | |
| CAM-33 Kits | X | X | | P |
| CAM-34 Campos de produto por grupo | X | | P | P |
| CAM-35 Produtos no negócio | X | | | P |

## 6. Lacunas e testes adicionados

**Antes desta rodada** a parte de servidor já estava bem coberta (mais de 150 testes de integração e unitários nesta área). Faltavam: obrigatório simples de campo, texto informativo, estrutura do formulário de cadastro, validação do redirecionamento do formulário externo, ciclo de vida de produto, família e grupo, e os fluxos de tela de formulário externo, campo com máscara e valor único e família/grupo.

**Escritos (arquivos novos):**

| Camada | Arquivo | Testes |
|---|---|---|
| Integração | `tests/AST.Comercial.Tests/Integracao/AceiteCamposTests.cs` | 5: `Obrigatorio_simples_exige_o_valor_mesmo_quando_a_tela_nao_envia_e_nao_deixa_apagar`, `Campo_guarda_o_texto_informativo_e_so_o_administrador_cria_campos`, `Formulario_de_cadastro_guarda_secao_largura_dica_e_obrigatorio_e_so_o_administrador_cria`, `Formulario_externo_valida_o_redirecionamento_e_devolve_agradecimento_e_endereco_no_envio`, `Produto_familia_e_grupo_criam_editam_filtram_e_somem_ao_excluir` |
| Vitest | `AST.Comercial.Web/src/components/produtos/__tests__/tiposProduto.spec.ts` | 5 (unidade em lista e texto livre, conversões de número e data do cadastro) |
| E2E | `AST.Comercial.Web/e2e/aceite-campos.e2e.ts` | 3 (formulário externo de ponta a ponta; campo com máscara e valor único; família, grupo e produto). **O integrador precisa rodar** (não foi possível rodar Playwright aqui). |

**Continua manual, e por quê:**

- Envio de arquivo pelo navegador, desenho de assinatura e janela de escolha de partes do kit: dependem de interação de arrastar ou desenhar que o Playwright do projeto ainda não tem.
- Tela de montar formulário de cadastro, tela de listas de opções e filtros de produto na lista: sem e2e; o servidor está coberto.
- Redirecionamento do formulário externo e iframe em página de terceiros: saem do domínio do teste.
- Troca de idioma da conta e leitura do título traduzido na tela.
- 429 na página pública (o limite é de 10 envios por IP em 10 minutos; o e2e não deve gastá-lo).

## 7. Pendências e riscos conhecidos

**Divergências entre os documentos e o código (comportamento real descrito):**

1. **Kits sem tela de montagem (8.3).** A paridade marca ✅, mas nenhuma tela chama a gravação da estrutura (`salvarKit` em `useKitProduto.ts` não é usado). Hoje o kit é criado só pela API. Exemplo de corpo para `PUT /odata/Produtos@Kit({id})` (administrador): `{ "EhKit": true, "PrecoPelasPartes": false, "Grupos": [{ "Chave": "cor", "Nome": "Cor", "ApenasUm": true }], "Partes": [{ "Grupo": null, "ProdutoId": 10, "Quantidade": 1, "Opcional": false }, { "Grupo": "cor", "ProdutoId": 11, "Quantidade": 1, "Opcional": false }, { "Grupo": "cor", "ProdutoId": 12, "Quantidade": 1, "Opcional": false }] }`. Limites: 100 partes, 20 grupos, grupo "apenas um" com ao menos 2 partes. O cliente deve decidir se aceita assim ou se pede a tela.
2. **Produto sem validação de nome e preço no servidor.** `ProdutoServico` grava o que vier; "Informe o nome do produto." e "preço válido" são conferidos só na tela. Integrações que gravam produto pela API podem criar produto sem nome ou com preço negativo.
3. **Largura em colunas:** a paridade (2.18) cita 1 a 4; a tela do formulário aceita 1 a 3 (seção e campo) e o servidor não confere o valor. A largura é uma propriedade do campo **no formulário**, não do campo.
4. **Obrigatório do formulário de cadastro só na tela** (cliente, contato, produto, atividade). O servidor exige o obrigatório do cadastro do campo e o do formulário do modelo de proposta. Já listado em `docs/resumo-fases.md`.
5. **Excluir grupo de produto não olha produtos que o usam.** A exclusão é lógica e o produto continua apontando para o grupo (a tela esconde grupos inativos).
6. `javascript:` no endereço de redirecionamento é barrado antes da validação do formulário, com 400 (proteção geral da API), e não com a mensagem de http/https (422).

**Riscos e limites já conhecidos:**

- "Valor único" é conferido na aplicação, sem índice no banco; dois envios simultâneos podem passar. No cliente novo, o valor é gravado depois do cadastro.
- Importação de planilha e integrações gravam campos personalizados sem as regras de obrigatório e de permissão por campo.
- No cadastro de um registro novo, as fórmulas condicionais (ocultar, obrigar, bloquear) só valem depois de salvo.
- Se o envio de um anexo falhar na criação de um registro, o registro fica salvo sem o arquivo (a tela avisa). Arquivos de campos ou registros excluídos não são apagados do disco.
- Filtro de itens de campo lê até 1.000 candidatos por busca.
- Cliente ou contato reaproveitado pelo formulário externo não é atualizado com os dados novos.
- O limite de envios do formulário externo fica em memória do processo: reiniciar a API zera a contagem.
- Alterar o cadastro de um campo grava na auditoria a entidade do campo com o id do campo. O histórico do cliente nº 3 pode mostrar a alteração do campo nº 3 (bug antigo; precisa de decisão do dono).
- Fora do escopo desta área: tipo acumulador (2.14) e gatilho "Campo alterado" (5.1).
