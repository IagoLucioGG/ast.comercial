using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class CorrigirCamposNativosEClienteFiscal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Bairro",
                table: "Cliente",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CodigoCnae",
                table: "Cliente",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Complemento",
                table: "Cliente",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InscricaoEstadual",
                table: "Cliente",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Pais",
                table: "Cliente",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            // Os seeds não atualizam registros já criados. Alinha os dados existentes com as propriedades reais
            // das entidades (a tela envia a chave do campo como nome da propriedade; chave inexistente = HTTP 400).
            // Nada é apagado: campos sem propriedade correspondente só são inativados.
            migrationBuilder.Sql(@"
-- Formulários: renomeia chaves para a propriedade real
UPDATE ""CampoFormulario"" cf SET ""NomeCampoFixo"" = 'Documento'
  FROM ""Formulario"" f WHERE cf.""FormularioId"" = f.""Id"" AND f.""EntidadeAlvo"" = 'Cliente' AND cf.""NomeCampoFixo"" = 'Cnpj';
UPDATE ""CampoFormulario"" cf SET ""NomeCampoFixo"" = 'PrecoCusto'
  FROM ""Formulario"" f WHERE cf.""FormularioId"" = f.""Id"" AND f.""EntidadeAlvo"" = 'Produto' AND cf.""NomeCampoFixo"" = 'Custo';
UPDATE ""CampoFormulario"" cf SET ""NomeCampoFixo"" = 'DataVencimento'
  FROM ""Formulario"" f WHERE cf.""FormularioId"" = f.""Id"" AND f.""EntidadeAlvo"" = 'Atividade' AND cf.""NomeCampoFixo"" = 'DataInicio';
UPDATE ""CampoFormulario"" cf SET ""NomeCampoFixo"" = 'ConcluidaEm'
  FROM ""Formulario"" f WHERE cf.""FormularioId"" = f.""Id"" AND f.""EntidadeAlvo"" = 'Atividade' AND cf.""NomeCampoFixo"" = 'DataFim';

-- Formulários: inativa campos sem propriedade correspondente
UPDATE ""CampoFormulario"" cf SET ""Ativo"" = false
  FROM ""Formulario"" f WHERE cf.""FormularioId"" = f.""Id"" AND (
       (f.""EntidadeAlvo"" = 'Cliente' AND cf.""NomeCampoFixo"" IN ('Facebook','DataNascimento','Latitude','Longitude'))
    OR (f.""EntidadeAlvo"" = 'PessoaContato' AND cf.""NomeCampoFixo"" = 'Departamento')
    OR (f.""EntidadeAlvo"" = 'Empresa' AND cf.""NomeCampoFixo"" = 'Site')
    OR (f.""EntidadeAlvo"" = 'Atividade' AND cf.""NomeCampoFixo"" = 'Status'));

-- Campos nativos: renomeia chaves
UPDATE ""Campo"" SET ""Chave"" = 'Cliente_Documento' WHERE ""Nativo"" AND ""Chave"" = 'Cliente_Cnpj';
UPDATE ""Campo"" SET ""Chave"" = 'Negocio_FechadoEm', ""Nome"" = 'Fechado em' WHERE ""Nativo"" AND ""Chave"" = 'Negocio_DataFechamento';
UPDATE ""Campo"" SET ""Chave"" = 'Negocio_PrevisaoFechamento', ""Nome"" = 'Previsão de fechamento' WHERE ""Nativo"" AND ""Chave"" = 'Negocio_DataPrevistaFechamento';
UPDATE ""Campo"" SET ""Chave"" = 'Proposta_DataExpiracao' WHERE ""Nativo"" AND ""Chave"" = 'Proposta_DataValidade';
UPDATE ""Campo"" SET ""Chave"" = 'Produto_PrecoCusto' WHERE ""Nativo"" AND ""Chave"" = 'Produto_Custo';
UPDATE ""Campo"" SET ""Chave"" = 'Atividade_DataVencimento', ""Nome"" = 'Data de vencimento' WHERE ""Nativo"" AND ""Chave"" = 'Atividade_DataInicio';
UPDATE ""Campo"" SET ""Chave"" = 'Atividade_ConcluidaEm', ""Nome"" = 'Concluída em' WHERE ""Nativo"" AND ""Chave"" = 'Atividade_DataFim';

-- Campos nativos: inativa os que não têm propriedade na entidade
UPDATE ""Campo"" SET ""Ativo"" = false WHERE ""Nativo"" AND ""Chave"" IN (
  'Cliente_Cpf','Cliente_Facebook','Cliente_Latitude','Cliente_Longitude','Cliente_DataNascimento',
  'Cliente_RecebeEmailMarketing','Cliente_Avatar','Negocio_Status','Negocio_Observacoes','Proposta_Status',
  'Atividade_Status','PessoaContato_Departamento','Empresa_Site');
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Bairro",
                table: "Cliente");

            migrationBuilder.DropColumn(
                name: "CodigoCnae",
                table: "Cliente");

            migrationBuilder.DropColumn(
                name: "Complemento",
                table: "Cliente");

            migrationBuilder.DropColumn(
                name: "InscricaoEstadual",
                table: "Cliente");

            migrationBuilder.DropColumn(
                name: "Pais",
                table: "Cliente");
        }
    }
}
