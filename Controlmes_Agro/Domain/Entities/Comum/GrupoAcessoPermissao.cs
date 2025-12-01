namespace Controlmes_Agro.Domain.Entities.Comum
{
    public class GrupoAcessoPermissao
    {
        public long Id { get; set; }
        public long IdGrupoAcesso { get; set; }
        public string NomePermissaoCedida { get; set; } = "";
    }
}
