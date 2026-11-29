using API_TCC.DTOs;
using ApiTCC.Data;
using ApiTCC.DTOs;
using ApiTCC.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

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
                // 1. Usa a mesma claim "Cpf" que funciona no PasseioController
                string? cpfLogado = User.FindFirstValue("Cpf")?.Trim();

                if (string.IsNullOrWhiteSpace(cpfLogado))
                    return BadRequest("Usuário não identificado no token (claim 'Cpf' ausente).");

                var passeio = await _context.TB_PASSEIOS.FirstOrDefaultAsync(p => p.IdPasseio == dto.IdPasseio);
                if (passeio == null)
                    return BadRequest("Passeio não encontrado.");

                if (passeio.StatusPass != StatusPasseio.Finalizado)
                    return BadRequest("Só é possível avaliar um passeio finalizado.");

                bool ehDonoDoPasseio = passeio.CpfDono?.Trim() == cpfLogado;
                bool ehWalkerDoPasseio = passeio.CpfPetwalker?.Trim() == cpfLogado;

                // 2. Usa BadRequest com mensagem em vez de Forbid("...") vazio
                if (!ehDonoDoPasseio && !ehWalkerDoPasseio)
                    return BadRequest("Você não participou deste passeio.");

                // 3. Verifica duplicidade sem precisar da coluna CpfAvaliador
                bool jaAvaliou = ehWalkerDoPasseio
                    ? await _context.TB_AVALIACOES.AnyAsync(a => a.IdPasseio == dto.IdPasseio && a.Comentario != null && a.Comentario.StartsWith("W|"))
                    : await _context.TB_AVALIACOES.AnyAsync(a => a.IdPasseio == dto.IdPasseio && (a.Comentario == null || !a.Comentario.StartsWith("W|")));

                if (jaAvaliou)
                    return BadRequest("Você já avaliou este passeio.");

                var avaliacao = new Avaliacao
                {
                    IdPasseio = passeio.IdPasseio,
                    Rga = passeio.Rga,
                    CpfPetwalker = passeio.CpfPetwalker,
                    Nota = dto.Nota,
                    Comentario = ehWalkerDoPasseio ? $"W|{dto.Comentario ?? string.Empty}" : dto.Comentario,
                    DataPublicacao = DateTime.Now
                };

                await _context.TB_AVALIACOES.AddAsync(avaliacao);
                await _context.SaveChangesAsync();

                // 4. Atualiza AvaliacaoMedia do Petwalker apenas com notas enviadas pelos Donos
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
                return BadRequest(ex.InnerException?.Message ?? ex.Message);
            }
        }

        [HttpGet("GetByPetwalker")]
        public async Task<IActionResult> GetByPetwalker(string cpfPetwalker)
        {
            var avaliacoes = await _context.TB_AVALIACOES
                .Where(a => a.CpfPetwalker == cpfPetwalker && (a.Comentario == null || !a.Comentario.StartsWith("W|")))
                .OrderByDescending(a => a.DataPublicacao)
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
            var avaliacoes = await _context.TB_AVALIACOES
                .Where(a => a.Rga == rga && a.CpfAvaliador == a.CpfPetwalker)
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

        [HttpGet("MediaUsuario/{cpf}")]
        public async Task<IActionResult> GetMediaUsuario(string cpf)
        {
            string cpfLimpo = cpf.Trim();

            var usuario = await _context.TB_USUARIOS
                .FirstOrDefaultAsync(u => u.Cpf.Trim() == cpfLimpo);

            if (usuario == null)
                return Ok(0.0);

 
            if (usuario.TipoUsuario == "Petwalker")
            {
                var perfil = await _context.TB_PETWALKER_PERFIL
                    .FirstOrDefaultAsync(p => p.Cpf.Trim() == cpfLimpo);

                return Ok(perfil != null ? (double)perfil.AvaliacaoMedia : 0.0);
            }


            var notas = await (from a in _context.TB_AVALIACOES
                               join p in _context.TB_PASSEIOS on a.IdPasseio equals p.IdPasseio
                               where p.CpfDono.Trim() == cpfLimpo
                                  && a.Comentario != null
                                  && a.Comentario.StartsWith("W|")
                               select (double)a.Nota)
                              .ToListAsync();

            double media = notas.Count > 0 ? Math.Round(notas.Average(), 1) : 0.0;

            return Ok(media);
        }
    }
 }
