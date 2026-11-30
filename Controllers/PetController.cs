using API_TCC.DTOs;
using ApiTCC.Data;
using ApiTCC.Models;
using ApiTCC.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System.Security.Claims;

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
            return await _context.TB_PETS.AnyAsync(x => x.Rga.ToLower() == rga.ToLower());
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
        [HttpDelete("{*rga}")]
        public async Task<IActionResult> ExcluirPet(string rga)
        {
            try
            {
                string? cpfLogado = User.FindFirstValue("Cpf");
                if (cpfLogado == null)
                    return Unauthorized();

                string rgaLimpo = Uri.UnescapeDataString(rga).Trim();
                string cpfLimpo = cpfLogado.Trim();

                bool petExiste = await _context.TB_PETS
                    .AnyAsync(p => p.Rga.Trim() == rgaLimpo && p.CpfDono.Trim() == cpfLimpo);

                if (!petExiste)
                    return NotFound("Pet não encontrado.");

                var idsPasseios = await _context.TB_PETS
                    .Where(p => p.Rga.Trim() == rgaLimpo && p.CpfDono.Trim() == cpfLimpo)
                    .SelectMany(p => p.Passeios)
                    .Select(pa => pa.IdPasseio)
                    .ToListAsync();

                var idsAvaliacoesPet = await _context.TB_PETS
                    .Where(p => p.Rga.Trim() == rgaLimpo && p.CpfDono.Trim() == cpfLimpo)
                    .SelectMany(p => p.Avaliacoes)
                    .Select(a => a.Id)
                    .ToListAsync();

                // 1. Remove avaliações vinculadas ao pet ou aos passeios dele
                if (idsAvaliacoesPet.Any() || idsPasseios.Any())
                {
                    await _context.TB_AVALIACOES
                        .Where(a => idsAvaliacoesPet.Contains(a.Id) || idsPasseios.Contains(a.IdPasseio))
                        .ExecuteDeleteAsync();
                }

                // 2. Remove transações e passeios vinculados ao pet
                if (idsPasseios.Any())
                {
                    await _context.TB_TRANSACOES
                        .Where(t => idsPasseios.Contains(t.IdPasseio))
                        .ExecuteDeleteAsync();

                    await _context.TB_PASSEIOS
                        .Where(pa => idsPasseios.Contains(pa.IdPasseio))
                        .ExecuteDeleteAsync();
                }

                // 3. Remove o pet
                await _context.TB_PETS
                    .Where(p => p.Rga.Trim() == rgaLimpo && p.CpfDono.Trim() == cpfLimpo)
                    .ExecuteDeleteAsync();

                return NoContent();
            }
            catch (Exception ex)
            {
                return BadRequest("Não foi possível excluir o pet: " + (ex.InnerException?.Message ?? ex.Message));
            }
        }
    }
}