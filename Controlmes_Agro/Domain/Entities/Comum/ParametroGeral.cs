namespace Controlmes_Agro.Domain.Entities.Comum
{
    public class ParametroGeral
    {
        public long Id { get; set; }
        public long IdPerfilEmpresa { get; set; }

        public string Chave { get; set; } = "";
        public string? Valor { get; set; }
        public bool Inativo { get; set; }

        public DateTime? DataInclusao { get; set; }
        public string? LoginInclusao { get; set; }
        public DateTime? DataUltimaAlteracao { get; set; }
        public string? LoginUltimaAlteracao { get; set; }
    }
}
