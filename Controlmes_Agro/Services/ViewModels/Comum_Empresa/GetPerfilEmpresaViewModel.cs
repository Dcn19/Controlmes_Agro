using System;
using System.Collections.Generic;

namespace Controlmes_Agro.Services.ViewModels.Comum_Empresa
{
    public class GetPerfilEmpresaViewModel
    {
        public long Id { get; set; }
        public string CNPJ { get; set; } = "";
        public string NomeFantasia { get; set; } = "";
        public string RazaoSocial { get; set; } = "";

        // Base64 da logo (pode ser null)
        public string? ImagemLogomarcaRelatorios { get; set; }

        public bool Inativo { get; set; }
        public DateTime? DataInclusao { get; set; }
        public string? LoginInclusao { get; set; }
        public DateTime? DataUltimaAlteracao { get; set; }
        public string? LoginUltimaAlteracao { get; set; }

        // AGORA: lista tipada para o shape solicitado
        public List<ParametroModuloOutViewModel> ListParametrosGerais { get; set; } = new();
    }
}
