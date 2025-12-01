namespace Controlmes_Agro.Services.ViewModels.Comum_Empresa
{
    public class ParametroModuloOutViewModel
    {
        public long Id { get; set; }                 // id do registro ParametroGeral
        public int IdParametro { get; set; }        // extraído de "modulo:{id}" ou mapeado
        public string Parametro { get; set; } = ""; // ex.: "ACESSO_MODULO_HISTORIADOR"
        public bool PermissaoConcedida { get; set; } // true/false a partir de Valor
    }
}
