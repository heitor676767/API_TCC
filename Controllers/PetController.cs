using ApiTCC.Data;
using ApiTCC.Models;
using ApiTCC.Utils;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using API_TCC.DTOs;

namespace API_TCC.Controllers
{
    [Authorize]
    [ApiController]
    [Route("[controller]")]
    public class PetController : ControllerBase
    {
        private readonly DataContext _context;
        public readonly IConfiguration _configuration;

        public PetController(DataContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }


        private async Task<bool> PetExistente(string rga)
        {
            if (await _context.TB_PETS.AnyAsync(x => x.Rga.ToLower() == rga.ToLower()))
            {
                return true;
            }
            return false;
        }
        [AllowAnonymous]
        [HttpPost("Registrar")]
        public async Task<IActionResult> RegistrarPet(PetDto dto)
        {
            try
            {
                if (await PetExistente(dto.Rga))
                    throw new System.Exception("Animal ja cadastrado");

                var novoPet = new Pet
                {
                    Rga = dto.Rga,
                    Nome = dto.Nome,
                    Especie = dto.Especie,
                    Raca = dto.Raca,
                    Descricao = dto.Descricao,
                    Peso = dto.Peso,
                    Porte = dto.Porte,
                    Sexo = dto.Sexo,
                    CpfDono = dto.CpfDono,
                };
                await _context.TB_PETS.AddAsync(novoPet);
                await _context.SaveChangesAsync();

                return Ok(novoPet.Id);
            }
            catch (System.Exception ex)
            {
                return BadRequest(ex.Message + " _ " + ex.InnerException);
            }
        }

        [AllowAnonymous]
        [HttpGet("GetMeusPets")]
        public async Task<IActionResult> GetPets(string cpfDono)
        {
            try
            {
                List<Pet> pets = await _context.TB_PETS.Where(p => p.CpfDono == cpfDono).ToListAsync();
                return Ok(pets);
            }
            catch (System.Exception ex)
            {
                return BadRequest(ex.Message + " _ " + ex.InnerException);
            }

        }

        [Authorize]
        [HttpDelete("{rga}")]
        public async Task<IActionResult> ExcluirPet(string rga)
        {
            try
            {
                string? cpfLogado = User.FindFirstValue("Cpf");
                if (cpfLogado == null)
                    return Unauthorized();

                string rgaLimpo = rga.Trim();

                var pet = await _context.TB_PETS
                    .Include(p => p.Avaliacoes)
                    .Include(p => p.Passeios)
                    .FirstOrDefaultAsync(p => p.Rga.Trim() == rgaLimpo && p.CpfDono.Trim() == cpfLogado.Trim());

                if (pet == null)
                    return NotFound("Pet não encontrado.");

                var idsPasseios = pet.Passeios.Select(p => p.IdPasseio).ToList();

                var avaliacoesPasseios = await _context.TB_AVALIACOES
                    .Where(a => idsPasseios.Contains(a.IdPasseio))
                    .ToListAsync();

                var todasAvaliacoes = pet.Avaliacoes
                    .Concat(avaliacoesPasseios)
                    .DistinctBy(a => a.Id)
                    .ToList();

                if (todasAvaliacoes.Any())
                    _context.TB_AVALIACOES.RemoveRange(todasAvaliacoes);

                if (pet.Passeios.Any())
                    _context.TB_PASSEIOS.RemoveRange(pet.Passeios);

                // Garante que nenhuma Avaliacao rastreada via shadow FK fique órfã ao apagar o Passeio
                foreach (var entry in _context.ChangeTracker.Entries<Avaliacao>()
                    .Where(e => e.State == EntityState.Unchanged || e.State == EntityState.Modified))
                {
                    entry.State = EntityState.Deleted;
                }

                _context.TB_PETS.Remove(pet);
                await _context.SaveChangesAsync();

                return NoContent();
            }
            catch (Exception ex)
            {
                return BadRequest("Não foi possível excluir o pet: " + (ex.InnerException?.Message ?? ex.Message));
            }
        }
    }
}