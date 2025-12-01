using Controlmes_Agro.Domain.Entities.Comum;
using Microsoft.EntityFrameworkCore;

namespace Controlmes_Agro.Infrastructure
{
    public class CmesDbContext : DbContext
    {
        public CmesDbContext(DbContextOptions<CmesDbContext> options) : base(options) { }

        // --- DbSets existentes ---
        public DbSet<Usuario> Usuarios => Set<Usuario>();
        public DbSet<GrupoAcesso> GruposAcesso => Set<GrupoAcesso>();
        public DbSet<GrupoAcessoPermissao> GruposAcessoPermissoes => Set<GrupoAcessoPermissao>();

        // --- Novos DbSets ---
        public DbSet<PerfilEmpresa> PerfisEmpresa => Set<PerfilEmpresa>();
        public DbSet<ParametroGeral> ParametrosGerais => Set<ParametroGeral>();

        protected override void OnModelCreating(ModelBuilder mb)
        {
            // Schema padrão do seu appsettings ("comum")
            mb.HasDefaultSchema("comum");

            // ===================== grupo_acesso =====================
            mb.Entity<GrupoAcesso>(b =>
            {
                b.ToTable("grupo_acesso");
                b.HasKey(x => x.Id);
                b.Property(x => x.Id).HasColumnName("id");
                b.Property(x => x.Nome).HasColumnName("nome").IsRequired();
            });

            // ===================== usuario =====================
            mb.Entity<Usuario>(b =>
            {
                b.ToTable("usuario");
                b.HasKey(x => x.Id);

                b.Property(x => x.Id).HasColumnName("id");
                b.Property(x => x.Login).HasColumnName("login").IsRequired();
                b.Property(x => x.NomeCompleto).HasColumnName("nome_completo").IsRequired();
                b.Property(x => x.Email).HasColumnName("email");
                b.Property(x => x.Cargo).HasColumnName("cargo");
                b.Property(x => x.SenhaHash).HasColumnName("senha_hash").IsRequired();
                b.Property(x => x.Inativo).HasColumnName("inativo").HasDefaultValue(false);
                b.Property(x => x.IdGrupoAcesso).HasColumnName("id_grupo_acesso");

                b.Property(x => x.DataInclusao).HasColumnName("data_inclusao");
                b.Property(x => x.LoginInclusao).HasColumnName("login_inclusao");
                b.Property(x => x.DataUltimaAlteracao).HasColumnName("data_ultima_alteracao");
                b.Property(x => x.LoginUltimaAlteracao).HasColumnName("login_ultima_alteracao");
                b.Property(x => x.DataUltimoAcesso).HasColumnName("data_ultimo_acesso");

                b.HasOne(x => x.GrupoAcesso)
                 .WithMany()
                 .HasForeignKey(x => x.IdGrupoAcesso);
            });

            // ===================== grupo_acesso_permissao =====================
            mb.Entity<GrupoAcessoPermissao>(b =>
            {
                b.ToTable("grupo_acesso_permissao");
                b.HasKey(x => x.Id);

                b.Property(x => x.Id).HasColumnName("id");
                b.Property(x => x.IdGrupoAcesso).HasColumnName("id_grupo_acesso").IsRequired();
                b.Property(x => x.NomePermissaoCedida).HasColumnName("nome_permissao_cedida").IsRequired();
            });

            // ===================== perfil_empresa =====================
            mb.Entity<PerfilEmpresa>(b =>
            {
                b.ToTable("perfil_empresa");
                b.HasKey(x => x.Id);

                b.Property(x => x.Id).HasColumnName("id");
                b.Property(x => x.Cnpj).HasColumnName("cnpj").IsRequired();
                b.Property(x => x.NomeFantasia).HasColumnName("nome_fantasia").IsRequired();
                b.Property(x => x.RazaoSocial).HasColumnName("razao_social").IsRequired();
                b.Property(x => x.ImagemLogomarcaRelatorios).HasColumnName("imagem_logomarca_relatorios"); // bytea
                b.Property(x => x.Inativo).HasColumnName("inativo");

                b.Property(x => x.DataInclusao).HasColumnName("data_inclusao");
                b.Property(x => x.LoginInclusao).HasColumnName("login_inclusao");
                b.Property(x => x.DataUltimaAlteracao).HasColumnName("data_ultima_alteracao");
                b.Property(x => x.LoginUltimaAlteracao).HasColumnName("login_ultima_alteracao");
            });

            // ===================== parametros_gerais =====================
            mb.Entity<ParametroGeral>(b =>
            {
                b.ToTable("parametros_gerais");
                b.HasKey(x => x.Id);

                b.Property(x => x.Id).HasColumnName("id");
                b.Property(x => x.IdPerfilEmpresa).HasColumnName("id_perfil_empresa").IsRequired();
                b.Property(x => x.Chave).HasColumnName("chave").IsRequired();
                b.Property(x => x.Valor).HasColumnName("valor");
                b.Property(x => x.Inativo).HasColumnName("inativo");

                b.Property(x => x.DataInclusao).HasColumnName("data_inclusao");
                b.Property(x => x.LoginInclusao).HasColumnName("login_inclusao");
                b.Property(x => x.DataUltimaAlteracao).HasColumnName("data_ultima_alteracao");
                b.Property(x => x.LoginUltimaAlteracao).HasColumnName("login_ultima_alteracao");
            });
        }
    }
}
