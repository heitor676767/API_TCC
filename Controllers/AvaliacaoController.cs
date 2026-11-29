using API_TCC.DTOs;
using ApiTCC.Data;
using ApiTCC.DTOs;
using ApiTCC.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ApiTCC.Controllers
{
    [Authorize]
    [ApiController]
    [Route("[controller]")]
    public class AvaliacaoController : ControllerBase
    {
        private readonly DataContext _context;

        public AvaliacaoController(DataContext context)
        {
            _context = context;
        }

        [HttpPost("Registrar")]
        public async Task<IActionResult> Registrar(CriarAvaliacaoDto dto)
        {
            try
            {
                string? cpfLogado = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                                 ?? User.FindFirst("cpf")?.Value;

                if (string.IsNullOrWhiteSpace(cpfLogado))
                    return Unauthorized("Usuário não identificado no token.");

                var passeio = await _context.TB_PASSEIOS.FirstOrDefaultAsync(p => p.IdPasseio == dto.IdPasseio);
                if (passeio == null)
                    return NotFound("Passeio não encontrado.");

                if (passeio.StatusPass != StatusPasseio.Finalizado)
                    return BadRequest("Só é possível avaliar um passeio finalizado.");

                bool ehDonoDoPasseio = passeio.DonoCpf == cpfLogado;
                bool ehWalkerDoPasseio = passeio.CpfPetwalker == cpfLogado;

                if (!ehDonoDoPasseio && !ehWalkerDoPasseio)
                    return Forbid("Você não participou deste passeio.");

                // Verifica duplicidade usando as colunas já existentes (IdPasseio + prefixo "W|" no Comentario)
                bool jaAvaliou = ehWalkerDoPasseio
                    ? await _context.TB_AVALIACOES.AnyAsync(a => a.IdPasseio == dto.IdPasseio && a.Comentario != null && a.Comentario.StartsWith("W|"))
                    : await _context.TB_AVALIACOES.AnyAsync(a => a.IdPasseio == dto.IdPasseio && (a.Comentario == null || !a.Comentario.StartsWith("W|")));

                if (jaAvaliou)
                    return BadRequest("Você já avaliou este passeio.");

                // Se for o Petwalker avaliando o Pet/Dono, marca internamente com "W|"
                string? comentarioSalvo = ehWalkerDoPasseio
                    ? $"W|{dto.Comentario ?? string.Empty}"
                    : dto.Comentario;

                var avaliacao = new Avaliacao
                {
                    IdPasseio = passeio.IdPasseio,
                    Rga = passeio.Rga,
                    CpfPetwalker = passeio.CpfPetwalker,
                    Nota = dto.Nota,
                    Comentario = comentarioSalvo,
                    DataPublicacao = DateTime.Now
                };

                await _context.TB_AVALIACOES.AddAsync(avaliacao);
                await _context.SaveChangesAsync();

                // Se quem avaliou foi o Dono, recalcula a média do Petwalker ignorando as avaliações marcadas com "W|"
                if (ehDonoDoPasseio)
                {
                    double mediaWalker = await _context.TB_AVALIACOES
                        .Where(a => a.CpfPetwalker == passeio.CpfPetwalker && (a.Comentario == null || !a.Comentario.StartsWith("W|")))
                        .AverageAsync(a => (double)a.Nota);

                    var perfil = await _context.TB_PETWALKER_PERFIL
                        .FirstOrDefaultAsync(p => p.Cpf == passeio.CpfPetwalker);

                    if (perfil != null)
                    {
                        perfil.AvaliacaoMedia = (decimal)Math.Round(mediaWalker, 1);
                        await _context.SaveChangesAsync();
                    }
                }

                return Ok(avaliacao.Id);
            }
            catch (Exception ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [HttpGet("GetByPetwalker")]
        public async Task<IActionResult> GetByPetwalker(string cpfPetwalker)
        {
            // Traz apenas avaliações feitas pelos Donos (sem o prefixo "W|")
            var avaliacoes = await _context.TB_AVALIACOES
                .Where(a => a.CpfPetwalker == cpfPetwalker && (a.Comentario == null || !a.Comentario.StartsWith("W|")))
                .Select(a => new AvaliacaoDto
                {
                    Id = a.Id,
                    Comentario = a.Comentario,
                    Nota = a.Nota,
                    DataPublicacao = a.DataPublicacao
                })
                .ToListAsync();

            return Ok(avaliacoes);
        }

        [HttpGet("GetByPet")]
        public async Task<IActionResult> GetByPet(string rga)
        {
            // Traz apenas avaliações feitas pelos Petwalkers (com prefixo "W|") e limpa o prefixo antes de retornar
            var lista = await _context.TB_AVALIACOES
                .Where(a => a.Rga == rga && a.Comentario != null && a.Comentario.StartsWith("W|"))
                .ToListAsync();

            var avaliacoes = lista.Select(a => new AvaliacaoDto
            {
                Id = a.Id,
                Comentario = a.Comentario!.Length > 2 ? a.Comentario.Substring(2) : null,
                Nota = a.Nota,
                DataPublicacao = a.DataPublicacao
            }).ToList();

            return Ok(avaliacoes);
        }
    }
}
