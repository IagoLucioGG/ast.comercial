# Como continuar em outra máquina

Atualizado em 02/12/2026.

## 1. Onde baixar

- Repositório: https://github.com/IagoLucioGG/ast.comercial
- **Branch de trabalho: `feature/prontidao-erp`** (tem tudo desta etapa, incluindo os commits de Pedidos e testes).
- Não usar `main` para continuar: ela ainda não tem nada disto.

```powershell
git clone https://github.com/IagoLucioGG/ast.comercial.git
cd ast.comercial
git checkout feature/prontidao-erp
```

Se o repositório já estiver clonado no notebook:

```powershell
git fetch origin
git checkout feature/prontidao-erp
git pull
```

## 2. O que instalar

| Ferramenta | Versão | Observação |
|---|---|---|
| .NET SDK | 10 | O projeto é `net10.0`. SDK 9 não compila. |
| Node.js | 22.18+ ou 24.12+ | Exigido pelo `package.json` do front. |
| PostgreSQL | 16 ou mais novo | Na máquina antiga foi usado o 18. |

## 3. Banco e configuração

1. Crie um banco vazio no Postgres (qualquer nome, ex.: `ast_comercial`).
2. **Não edite o `appsettings.json` versionado.** Crie um `appsettings.Development.json` na raiz (o `.gitignore` já ignora esse arquivo) só com a sua conexão:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=ast_comercial;Username=postgres;Password=SUA_SENHA"
  }
}
```

3. Ao subir, a API aplica todas as migrations e os seeds sozinha. O banco começa vazio, sem os dados de teste da máquina antiga.

## 4. Como rodar

API (na raiz do repositório):

```powershell
$env:ASPNETCORE_ENVIRONMENT='Development'
dotnet run --urls http://localhost:5080 --no-launch-profile
```

Front (em `AST.Comercial.Web`):

```powershell
npm install
npm run dev
```

## 5. URLs

| O quê | URL |
|---|---|
| Sistema (tela) | http://localhost:5173 |
| API | http://localhost:5080 |
| OData (metadados) | http://localhost:5080/odata/$metadata |

O Vite repassa `/api` e `/odata` para a porta 5080, então basta abrir a 5173.

Login inicial do seed: `admin@astcomercial.com` / `admin123`.

## 6. Testes e checagens

```powershell
# testes do backend (pare a API antes, senão o .exe fica travado)
cd tests/AST.Comercial.Tests
dotnet test

# front
cd AST.Comercial.Web
npx vue-tsc --build
npm run build
```

Na última execução: 100 testes passando, type-check e build sem erros.

---

## 7. O que foi feito nesta etapa

Objetivo: deixar o núcleo do CRM (clientes, pessoas, campos, funil, negócio ganho) pronto para mandar vendas ganhas ao ERP (Bimer).

**Clientes e campos**
- Cliente ganhou dados fiscais: Inscrição Estadual, CNAE, Bairro, Complemento, País.
- Os campos nativos do seed foram corrigidos para bater com as propriedades reais (um teste confere isso automaticamente).
- Campos personalizados entram nos formulários pelo seletor "Adicionar campo" e são gravados por `api/valores-campo/{entidade}/{id}`.
- Duplicidade de cliente: CNPJ/CPF repetido bloqueia (com ou sem máscara); nome repetido pergunta antes de salvar. Importações não verificam.
- Erros da API aparecem em texto legível na tela.

**Funil e negócio ganho**
- Cada funil tem 3 regras opcionais para ganhar: exigir contato principal, exigir produtos, exigir dados do cliente (Administração → Funis). Vêm desligadas.
- Ao ganhar, um modal mostra o que falta; a API também recusa (422) se houver pendência.
- Negócio tem contato principal (escolhido na criação ou pelo botão "Tornar principal").

**Integração com o ERP**
- O envio da venda ganha leva cliente completo (fiscal + endereço + campos personalizados), contato, responsável, moeda, funil/etapa/status, campos do negócio e itens.
- Nos mapeamentos dá para usar caminhos como `Cliente.DocumentoNumeros`, `Contato.Email`, `Cliente.Campos.<chave do campo>` e `itens[*].qtd`.
- Testado com um ERP falso local: o JSON chegou completo, com o token Bearer. Com o ERP fora do ar, a venda é ganha normalmente e a falha fica no log da integração.
- Corrigido: criar fluxo/mapeamento/etapa pela API sempre falhava (422). Agora as rotas são `odata/FluxosIntegracao`, `odata/MapeamentosIntegracao` e `odata/EtapasFluxoIntegracao`.

**Pedidos escondido por configuração**
- Administração → Dados da empresa → "As vendas ganhas seguem para um ERP" + "Nome do ERP".
- Ligado: Pedidos some do menu, a rota `/pedidos` volta para o início e a API responde 404 em Pedidos (até para o administrador).

**Outros**
- Corrigido o 500 em `GET /odata`.
- Visualizações salvas deixaram de dar 400 nas telas de Campos e Integrações.
- Testes xUnit novos para rotas, seeds, payload do ERP, validação de ganho e conversão de campos.

## 8. Pendências

**Dependem de você / do Bimer**
- [ ] Definir o endpoint do Bimer que recebe a venda, o formato do JSON e os campos obrigatórios.
- [ ] Definir como o cliente é casado com o Bimer (CNPJ? código no ERP?) e o que fazer se ele não existir lá.
- [ ] Configurar a integração real (URL, autenticação) e os mapeamentos.

**Técnicas**
- [ ] Não existe tela para configurar fluxos e mapeamentos de integração; hoje é só pela API.
- [ ] Verificar se há nova tentativa automática quando o envio ao ERP falha (hoje fica só o log de erro).
- [ ] Gravar no negócio a chave devolvida pelo ERP (ex.: número do pedido no Bimer).
- [ ] Conferir se o detalhe do cliente mostra os campos personalizados fora do formulário de edição.
- [ ] `.github/workflows/ci.yml` existe só na máquina antiga: a credencial usada lá não tinha permissão `workflow` para enviar. Pedir para quem tem acesso (Iago) subir o CI.
- [ ] Mesclar `feature/prontidao-erp` na `main` (via Pull Request) quando validado.
- [ ] Adiado a pedido: segredos fora do `appsettings.json` (chave JWT está no arquivo) e criptografia das credenciais de integração.
- [ ] Pacote `Microsoft.OpenApi` 2.0.0 tem alerta de vulnerabilidade alta (NU1903); atualizar.

**Pausado**
- Módulo Pedidos está pronto, mas pausado. Fica escondido quando "vendas integradas ao ERP" estiver ligado.
