namespace Controlmes_Agro.Domain.Entities.Comum
{
    public class PerfilEmpresa
    {
        public long Id { get; set; }
        public string Cnpj { get; set; } = "";
        public string NomeFantasia { get; set; } = "";
        public string RazaoSocial { get; set; } = "";
        public byte[]? ImagemLogomarcaRelatorios { get; set; }
        public bool Inativo { get; set; }

        public DateTime? DataInclusao { get; set; }
        public string? LoginInclusao { get; set; }
        public DateTime? DataUltimaAlteracao { get; set; }
        public string? LoginUltimaAlteracao { get; set; }
    }
}
