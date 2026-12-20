import { describe, expect, it } from 'vitest'
import { exemploCurl, limparMapeamento, paraWebcal, tokenResumido, urlPublica } from '../integracoesProntas'

describe('urlPublica', () => {
  it('usa o endereço configurado no servidor e remove a barra final', () => {
    expect(urlPublica('/api/publico/agenda/abc.ics', 'https://crm.exemplo.com.br/', 'http://localhost')).toBe('https://crm.exemplo.com.br/api/publico/agenda/abc.ics')
  })
  it('sem endereço configurado, usa o do navegador', () => {
    expect(urlPublica('/api/publico/rd-station/t', null, 'http://localhost:5173')).toBe('http://localhost:5173/api/publico/rd-station/t')
  })
})

describe('paraWebcal', () => {
  it('troca http e https por webcal', () => {
    expect(paraWebcal('https://crm.exemplo.com.br/api/publico/agenda/a.ics')).toBe('webcal://crm.exemplo.com.br/api/publico/agenda/a.ics')
    expect(paraWebcal('http://localhost/a.ics')).toBe('webcal://localhost/a.ics')
  })
})

describe('tokenResumido', () => {
  it('mostra só o começo e o fim de um token longo', () => {
    expect(tokenResumido('abcdefghijklmnopqrstuvwxyz')).toBe('abcdef…wxyz')
  })
  it('mantém um token curto', () => {
    expect(tokenResumido('curto')).toBe('curto')
  })
})

describe('limparMapeamento', () => {
  it('descarta linhas em branco e apara os textos', () => {
    expect(limparMapeamento([
      { origem: ' name ', destino: 'PessoaContato.Nome' },
      { origem: '', destino: 'Cliente.Nome' },
      { origem: 'company', destino: '' },
    ])).toEqual([{ origem: 'name', destino: 'PessoaContato.Nome' }])
  })
  it('mantém só a última origem de cada destino', () => {
    expect(limparMapeamento([
      { origem: 'company', destino: 'Cliente.Nome' },
      { origem: 'name', destino: 'Cliente.Nome' },
    ])).toEqual([{ origem: 'name', destino: 'Cliente.Nome' }])
  })
})

describe('exemploCurl', () => {
  it('monta o comando com o endereço e o cabeçalho da chave', () => {
    const t = exemploCurl('https://crm.exemplo.com.br/')
    expect(t).toContain('curl -X POST https://crm.exemplo.com.br/api/hooks')
    expect(t).toContain('X-Api-Key')
  })
})
