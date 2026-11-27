namespace ApiTCC.Models
{
    public class CartaoUsuario
    {
        public Guid Id { get; set; }
        public string CpfUsuario { get; set; } = default!;
        public string Bandeira { get; set; } = default!;
        public string Tipo { get; set; } = default!;
        public string UltimosDigitos { get; set; } = default!;
        public string NomeTitular { get; set; } = default!;
        public string Validade { get; set; } = default!;
        public DateTime DataCriacao { get; set; } = DateTime.UtcNow;
        public bool Ativo { get; set; } = true;

        public Usuario Usuario { get; set; } = default!;
    }
}
