using API_TCC.DTOs;
using ApiTCC.Data;
using ApiTCC.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
                    Ativo = true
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
                List<Pet> pets = await _context.TB_PETS
                    .Where(p => p.CpfDono == cpfDono && p.Ativo)
                    .ToListAsync();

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

                var pet = await _context.TB_PETS
                    .FirstOrDefaultAsync(p => p.Rga.Trim() == rgaLimpo
                                           && p.CpfDono.Trim() == cpfLimpo
                                           && p.Ativo);

                if (pet == null)
                    return NotFound("Pet não encontrado.");

                pet.Ativo = false;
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