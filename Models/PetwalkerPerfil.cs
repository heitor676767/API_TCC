using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ApiTCC.Models
{
        public class PetwalkerPerfil
        {
            public string Cpf { get; set; } // PK e FK -> Usuario.Cpf

            public bool Disponibilidade { get; set; } = false;

            public string AreaAtendimento { get; set; }

            public decimal? Latitude { get; set; }

            public decimal? Longitude { get; set; }
            
            // Navegação 1:1 com Usuario
            public Usuario Usuario { get; set; }

            // Navegação 1:N
            public ICollection<Avaliacao> Avaliacoes { get; set; } = new List<Avaliacao>();

            public ICollection<Passeio> Passeios { get; set; } = new List<Passeio>();

            public decimal AvaliacaoMedia { get; set; } = 0;
    }
}
