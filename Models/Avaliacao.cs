using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ApiTCC.Models
{
    public class Avaliacao
    {
        public int Id { get; set; }

        public string? Comentario { get; set; } // opcional (aceita null)

        public int Nota { get; set; }

        public DateTime DataPublicacao { get; set; } = DateTime.Now; // default getdate()

        public string Rga { get; set; } = string.Empty; // char(7), FK -> Pet.Rga

        public string CpfPetwalker { get; set; } = string.Empty; // char(11), FK -> PetwalkerPerfil.Cpf

        public int IdPasseio { get; set; }

        public string CpfAvaliador { get; set; } = string.Empty; // char(11): CPF do Dono ou do Petwalker

        //Navegacao
        public Pet Pet { get; set; } = null!;
        public PetwalkerPerfil PetwalkerPerfil { get; set; } = null!;
        public Passeio Passeio { get; set; } = null!;
    }
}