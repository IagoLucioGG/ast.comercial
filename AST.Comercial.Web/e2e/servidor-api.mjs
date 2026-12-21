// Sobe a API só para os testes de ponta a ponta: banco próprio (apagado e recriado a cada execução),
// porta própria (5090) e binários próprios (bin/e2e), para não brigar com a API de desenvolvimento.
// As migrations e os seeds (admin, funil padrão, perfis) rodam no startup em Development.
import { spawn, spawnSync } from 'node:child_process'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import path from 'node:path'
import pg from 'pg'

const raiz = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..')
export const PORTA_API = Number(process.env.AST_E2E_PORTA_API ?? 5090)
export const BANCO = 'ast_comercial_e2e'

/** "Host=a;Port=5432;Database=x;Username=u;Password=p" → objeto do node-postgres. */
function lerConexao(texto) {
  const partes = Object.fromEntries(texto.split(';').filter(Boolean).map((p) => {
    const i = p.indexOf('=')
    return [p.slice(0, i).trim().toLowerCase(), p.slice(i + 1).trim()]
  }))
  return { host: partes.host, port: Number(partes.port ?? 5432), user: partes.username ?? partes['user id'], password: partes.password, database: partes.database }
}

function conexaoBase() {
  if (process.env.AST_E2E_CONEXAO) return process.env.AST_E2E_CONEXAO
  const json = JSON.parse(readFileSync(path.join(raiz, 'appsettings.Development.json'), 'utf8').replace(/^\uFEFF/, ''))
  return json.ConnectionStrings.DefaultConnection
}

async function recriarBanco(c) {
  const cliente = new pg.Client({ ...c, database: 'postgres' })
  await cliente.connect().catch((e) => {
    throw new Error(`PostgreSQL indisponível em ${c.host}:${c.port}. Suba o banco antes dos testes de ponta a ponta. (${e.message})`)
  })
  await cliente.query(`DROP DATABASE IF EXISTS "${BANCO}" WITH (FORCE)`)
  await cliente.end()
}

const c = lerConexao(conexaoBase())
await recriarBanco(c)

const saida = path.join(raiz, 'bin', 'e2e')
const build = spawnSync('dotnet', ['build', path.join(raiz, 'AST.Comercial.csproj'), '-c', 'Debug', '-o', saida, '-nologo', '-v', 'q'], { stdio: 'inherit', shell: false })
if (build.status !== 0) process.exit(build.status ?? 1)

const conexao = `Host=${c.host};Port=${c.port};Database=${BANCO};Username=${c.user};Password=${c.password}`
const api = spawn('dotnet', [path.join(saida, 'AST.Comercial.dll'), '--urls', `http://localhost:${PORTA_API}`], {
  cwd: raiz, // appsettings.json e wwwroot vêm da raiz do projeto
  // A saída padrão vai para o nada: o Playwright não lê o stdout do servidor, e com o log de cada SQL
  // o buffer enchia e a API travava ao escrever (as respostas iam de 30 ms a 10 s e depois paravam).
  // Só os avisos e erros seguem para o stderr, que o Playwright mostra.
  stdio: ['ignore', 'ignore', 'inherit'],
  env: {
    ...process.env,
    ASPNETCORE_ENVIRONMENT: 'Development',
    ConnectionStrings__DefaultConnection: conexao,
    DOTNET_CLI_TELEMETRY_OPTOUT: '1',
    // E-mails gravados como .eml (sem servidor de e-mail); o SMTP local de desenvolvimento não vale aqui.
    Email__Smtp__Host: '',
    App__UrlPublica: '', // link com a origem da tela de teste
    Email__Pasta: path.join(raiz, 'AST.Comercial.Web', 'e2e', '.emails'),
    Logging__LogLevel__Default: 'Warning',
    Logging__LogLevel__Microsoft__EntityFrameworkCore: 'Warning',
  },
})
const encerrar = () => { if (!api.killed) api.kill() }
process.on('SIGINT', encerrar)
process.on('SIGTERM', encerrar)
process.on('exit', encerrar)
api.on('exit', (codigo) => process.exit(codigo ?? 0))
