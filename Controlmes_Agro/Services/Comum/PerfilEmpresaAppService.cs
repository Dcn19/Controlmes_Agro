using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Controlmes_Agro.Domain.Entities.Comum;
using Controlmes_Agro.Domain.Repositories;
using Controlmes_Agro.Services.ViewModels.Comum_Empresa;

namespace Controlmes_Agro.Services.Comum
{
    public class PerfilEmpresaAppService
    {
        private readonly IPerfilEmpresaRepository _perfilRepo;
        private readonly IParametrosGeraisRepository _paramsRepo;

        public PerfilEmpresaAppService(
            IPerfilEmpresaRepository perfilRepo,
            IParametrosGeraisRepository paramsRepo)
        {
            _perfilRepo = perfilRepo;
            _paramsRepo = paramsRepo;
        }

        // ===== Helpers =====

        // Aceita { chave,valor } e/ou { idParametro } e converte para pares (chave,valor)
        private static IEnumerable<(string chave, string? valor)> NormalizarModulos(
            IEnumerable<ParametroGeralViewModel>? entrada)
        {
            if (entrada == null) yield break;

            foreach (var m in entrada)
            {
                var chave = (m.Chave ?? string.Empty).Trim();
                var valor = m.Valor;

                // Compat: se veio só IdParametro, derive chave/valor
                if (string.IsNullOrWhiteSpace(chave) && m.IdParametro.HasValue)
                {
                    chave = $"modulo:{m.IdParametro.Value}";
                    valor ??= "true";
                }

                if (string.IsNullOrWhiteSpace(chave))
                    continue;

                yield return (chave, valor);
            }
        }

        private static int TryExtrairIdModulo(string? chave)
        {
            if (string.IsNullOrWhiteSpace(chave)) return 0;
            const string prefixo = "modulo:";
            if (!chave.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase)) return 0;
            var span = chave.AsSpan(prefixo.Length);
            return int.TryParse(span, out var id) ? id : 0;
        }

        private static bool ToBool(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor)) return false;

            if (bool.TryParse(valor, out var b)) return b;

            // aceita "1"/"0" ou números
            if (int.TryParse(valor, out var i)) return i != 0;

            // aceita "yes"/"y"/"on"
            var v = valor.Trim().ToLowerInvariant();
            if (v is "y" or "yes" or "on") return true;
            if (v is "n" or "no" or "off") return false;

            // fallback: qualquer conteúdo não vazio vira true
            return true;
        }

        // Mapeia idParametro -> nome simbólico do módulo
        // 👉 Ajuste/dê manutenção neste dicionário conforme seus módulos
        private static string MapNomeModulo(int idParametro, string? chaveOriginal)
        {
            var mapa = new Dictionary<int, string>
            {
                { 5, "ACESSO_MODULO_HISTORIADOR" },
                { 2, "ACESSO_MODULO_RACAO" },
                // adicione aqui: { X, "SEU_PARAMETRO" }
            };

            if (idParametro > 0 && mapa.TryGetValue(idParametro, out var nome))
                return nome;

            // fallback baseado na chave, se existir
            if (!string.IsNullOrWhiteSpace(chaveOriginal))
                return chaveOriginal.Trim().ToUpperInvariant().Replace(':', '_');

            // fallback genérico
            return idParametro > 0 ? $"MODULO_{idParametro}" : "MODULO";
        }

        private static ParametroModuloOutViewModel MapToModuloOut(ParametroGeral p)
        {
            var idParam = TryExtrairIdModulo(p.Chave);
            return new ParametroModuloOutViewModel
            {
                Id = p.Id, // Id do registro em ParametroGeral
                IdParametro = idParam,
                Parametro = MapNomeModulo(idParam, p.Chave),
                PermissaoConcedida = ToBool(p.Valor)
            };
        }

        // ===== GETs =====

        public async Task<GetPerfilEmpresaViewModel?> GetAsync(CancellationToken ct = default)
        {
            var pe = await _perfilRepo.GetFirstAsync(ct);
            if (pe is null) return null;

            var vm = new GetPerfilEmpresaViewModel
            {
                Id = pe.Id,
                CNPJ = pe.Cnpj,
                NomeFantasia = pe.NomeFantasia,
                RazaoSocial = pe.RazaoSocial,
                DataInclusao = pe.DataInclusao,
                LoginInclusao = pe.LoginInclusao,
                DataUltimaAlteracao = pe.DataUltimaAlteracao,
                LoginUltimaAlteracao = pe.LoginUltimaAlteracao,
                Inativo = pe.Inativo,
                ImagemLogomarcaRelatorios = pe.ImagemLogomarcaRelatorios is null
                    ? null
                    : Convert.ToBase64String(pe.ImagemLogomarcaRelatorios)
            };

            var parametros = await _paramsRepo.GetAllByPerfilAsync(pe.Id, ct);
            vm.ListParametrosGerais = parametros.Select(MapToModuloOut).ToList();

            return vm;
        }

        public async Task<GetPerfilEmpresaViewModel?> GetByCnpjAsync(string cnpj, CancellationToken ct = default)
        {
            var pe = await _perfilRepo.GetByCnpjAsync(cnpj, ct);
            if (pe is null) return null;

            var vm = new GetPerfilEmpresaViewModel
            {
                Id = pe.Id,
                CNPJ = pe.Cnpj,
                NomeFantasia = pe.NomeFantasia,
                RazaoSocial = pe.RazaoSocial,
                DataInclusao = pe.DataInclusao,
                LoginInclusao = pe.LoginInclusao,
                DataUltimaAlteracao = pe.DataUltimaAlteracao,
                LoginUltimaAlteracao = pe.LoginUltimaAlteracao,
                Inativo = pe.Inativo,
                ImagemLogomarcaRelatorios = pe.ImagemLogomarcaRelatorios is null
                    ? null
                    : Convert.ToBase64String(pe.ImagemLogomarcaRelatorios)
            };

            var parametros = await _paramsRepo.GetAllByPerfilAsync(pe.Id, ct);
            vm.ListParametrosGerais = parametros.Select(MapToModuloOut).ToList();

            return vm;
        }

        // ===== POST/PUT (gravar/atualizar perfil + módulos) =====

        public async Task<PerfilEmpresa?> SaveAsync(SetPerfilEmpresaViewModel req, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(req.NomeFantasia))
                return null; // legado: adiciona erro e retorna null

            byte[]? logoBytes = null;
            if (!string.IsNullOrEmpty(req.ImagemLogomarcaRelatorios))
                logoBytes = Convert.FromBase64String(req.ImagemLogomarcaRelatorios);

            // upsert por CNPJ
            var cnpj = (req.CNPJ ?? "").Trim();
            var perfil = await _perfilRepo.GetByCnpjAsync(cnpj, ct);

            var agora = DateTime.UtcNow;

            if (perfil == null)
            {
                perfil = new PerfilEmpresa
                {
                    Cnpj = cnpj,
                    NomeFantasia = req.NomeFantasia,
                    RazaoSocial = req.RazaoSocial ?? "",
                    ImagemLogomarcaRelatorios = logoBytes,
                    Inativo = false,
                    DataInclusao = agora,
                    LoginInclusao = req.LoginUsuario,
                    DataUltimaAlteracao = agora,
                    LoginUltimaAlteracao = req.LoginUsuario
                };
            }
            else
            {
                perfil.Cnpj = cnpj;
                perfil.NomeFantasia = req.NomeFantasia;
                perfil.RazaoSocial = req.RazaoSocial ?? "";
                perfil.ImagemLogomarcaRelatorios = logoBytes;
                perfil.DataUltimaAlteracao = agora;
                perfil.LoginUltimaAlteracao = req.LoginUsuario;
            }

            var saved = await _perfilRepo.SaveOrUpdateAsync(perfil, ct);

            // módulos: apaga e recria (mesma lógica do legado) — aceitando idParametro
            if (req.Modulos != null && saved != null)
            {
                await _paramsRepo.DeleteAllByPerfilAsync(saved.Id, ct);

                foreach (var (chave, valor) in NormalizarModulos(req.Modulos))
                {
                    var novo = new ParametroGeral
                    {
                        IdPerfilEmpresa = saved.Id,
                        Chave = chave,
                        Valor = valor,
                        Inativo = false,
                        DataInclusao = agora,
                        LoginInclusao = req.LoginUsuario,
                        DataUltimaAlteracao = agora,
                        LoginUltimaAlteracao = req.LoginUsuario
                    };
                    await _paramsRepo.SaveAsync(novo, ct);
                }
            }

            return saved;
        }
    }
}
