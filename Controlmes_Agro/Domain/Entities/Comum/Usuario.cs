using System;

namespace Controlmes_Agro.Domain.Entities.Comum
{
    public class Usuario
    {
        public long Id { get; set; }
        public string Login { get; set; } = "";
        public string NomeCompleto { get; set; } = "";
        public string? Email { get; set; }
        public string? Cargo { get; set; }

        // No banco é NOT NULL; aqui mantemos como string para refletir isso.
        public string SenhaHash { get; set; } = "";

        public bool Inativo { get; set; } = false;
        public long? IdGrupoAcesso { get; set; }

        public DateTime? DataInclusao { get; set; }
        public string? LoginInclusao { get; set; }
        public DateTime? DataUltimaAlteracao { get; set; }
        public string? LoginUltimaAlteracao { get; set; }
        public DateTime? DataUltimoAcesso { get; set; }

        public GrupoAcesso? GrupoAcesso { get; set; }
    }
}
