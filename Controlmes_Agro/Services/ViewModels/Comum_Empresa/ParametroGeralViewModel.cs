namespace Controlmes_Agro.Services.ViewModels.Comum_Empresa
{
    public class ParametroGeralViewModel
    {
        public string Chave { get; set; } = "";
        public string? Valor { get; set; }

        // compat com payload do front: { "idParametro": 5 }
        public int? IdParametro { get; set; }
    }
}
