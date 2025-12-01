using System.Collections.Generic;

namespace Controlmes_Agro.Services.ViewModels.Comum_Empresa
{
    public class SetPerfilEmpresaViewModel
    {
        public string? CNPJ { get; set; }
        public string NomeFantasia { get; set; } = "";
        public string? RazaoSocial { get; set; }
        // Base64 da logo (sem prefixo data:image/...), opcional
        public string? ImagemLogomarcaRelatorios { get; set; }

        // Quem está gravando (para auditoria)
        public string LoginUsuario { get; set; } = "";

        // Módulos/Parâmetros a gravar para este perfil
        public List<ParametroGeralViewModel>? Modulos { get; set; }
    }
}

