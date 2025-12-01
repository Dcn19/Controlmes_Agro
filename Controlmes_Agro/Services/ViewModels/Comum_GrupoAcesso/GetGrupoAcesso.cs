// Services/ViewModels/Comum_GrupoAcesso/GetGrupoAcesso.cs
namespace Controlmes_Agro.Services.ViewModels.Comum_GrupoAcesso
{
    public class GetGrupoAcesso
    {
        public long Id { get; set; }
        public string Nome { get; set; } = "";
        public List<string> Permissoes { get; set; } = new();
    }
}

