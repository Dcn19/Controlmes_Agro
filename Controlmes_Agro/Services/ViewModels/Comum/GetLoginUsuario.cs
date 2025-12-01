// Services/ViewModels/Comum/GetLoginUsuario.cs
using System;
using System.Collections.Generic;

namespace Controlmes_Agro.Services.ViewModels.Comum
{
    public class GetLoginUsuario
    {
        public long IdUsuario { get; set; }
        public string Login { get; set; } = "";
        public string NomeCompleto { get; set; } = "";
        public string Email { get; set; } = "";
        public string Cargo { get; set; } = "";
        public string? SenhaHash { get; set; }   // compat: pode remover depois
        public string Status { get; set; } = "ATIVO";
        public bool Inativo { get; set; }
        public string Token { get; set; } = "";
        public long IdGrupoAcesso { get; set; }
        public string NomeGrupoAcesso { get; set; } = "";
        public List<string> PermissoesCedidas { get; set; } = new();

        public DateTime? DataInclusao { get; set; }
        public string LoginInclusao { get; set; } = "";
        public DateTime? DataUltimoAcesso { get; set; }
        public DateTime? DataUltimaAlteracao { get; set; }
        public string LoginUltimaAlteracao { get; set; } = "";
    }
}

