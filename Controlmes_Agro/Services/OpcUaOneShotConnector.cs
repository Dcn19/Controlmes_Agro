// Services/OpcUaOneShotConnector.cs
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Configuration;
using UaStatusCodes = Opc.Ua.StatusCodes;

namespace Controlmes_Agro.OpcUa
{
    public sealed class OneShotConnectResult
    {
        public bool Success { get; set; }
        public string? SelectedEndpointUrl { get; set; }
        public string? SecurityPolicy { get; set; }
        public MessageSecurityMode SecurityMode { get; set; }
        public string? AuthenticationUsed { get; set; } // "Anonymous" | "UserName"
        public string? ServerApplicationUri { get; set; }
        public string? ServerProductUri { get; set; }
        public DateTime? ServerCurrentTimeUtc { get; set; }
        public string? Error { get; set; }
        public string[] Logs { get; set; } = Array.Empty<string>();
    }

    public interface IOpcUaOneShotConnector
    {
        Task<OneShotConnectResult> ConnectOnceAsync(
            string serverUrl,
            string? username = null,
            string? password = null,
            string? configPath = null,
            CancellationToken ct = default);
    }

    public sealed class OpcUaOneShotConnector : IOpcUaOneShotConnector
    {
        private readonly string _appName;
        public OpcUaOneShotConnector(string applicationName = "Controlmes_Agro.OpcUaOneShot")
        {
            _appName = applicationName;
        }

        public async Task<OneShotConnectResult> ConnectOnceAsync(
            string serverUrl,
            string? username = null,
            string? password = null,
            string? configPath = null,
            CancellationToken ct = default)
        {
            var log = new System.Collections.Generic.List<string>();
            void L(string m) { Console.WriteLine(m); log.Add(m); }

            var result = new OneShotConnectResult();

            if (string.IsNullOrWhiteSpace(serverUrl))
            {
                result.Success = false;
                result.Error = "URL do servidor vazia.";
                return result;
            }

            serverUrl = serverUrl.Trim();
            if (!serverUrl.StartsWith("opc.tcp://", StringComparison.OrdinalIgnoreCase))
                serverUrl = "opc.tcp://" + serverUrl;

            if (!Uri.TryCreate(serverUrl, UriKind.Absolute, out var endpointUri))
            {
                result.Success = false;
                result.Error = $"URL inválida: {serverUrl}";
                return result;
            }

            var app = new ApplicationInstance
            {
                ApplicationName = _appName,
                ApplicationType = ApplicationType.Client
            };

            try
            {
                // 1) Config/PKI
                if (!string.IsNullOrWhiteSpace(configPath) && File.Exists(configPath))
                {
                    L($"[INFO] Carregando configuração UA: {configPath}");
                    await app.LoadApplicationConfiguration(configPath, silent: false);
                }
                else
                {
                    L("[WARN] Sem config UA — criando configuração mínima com PKI local.");

                    var basePki = Path.Combine(AppContext.BaseDirectory, "pki");
                    Directory.CreateDirectory(Path.Combine(basePki, "own"));
                    Directory.CreateDirectory(Path.Combine(basePki, "trusted"));
                    Directory.CreateDirectory(Path.Combine(basePki, "rejected"));
                    Directory.CreateDirectory(Path.Combine(basePki, "issuers"));
                    Directory.CreateDirectory(Path.Combine(basePki, "issuers", "crl"));
                    Directory.CreateDirectory(Path.Combine(basePki, "export"));

                    app.ApplicationConfiguration = new ApplicationConfiguration
                    {
                        ApplicationName = _appName,
                        ApplicationType = ApplicationType.Client,
                        ApplicationUri = $"urn:{Utils.GetHostName()}:{_appName}",
                        SecurityConfiguration = new SecurityConfiguration
                        {
                            AutoAcceptUntrustedCertificates = true, // PROD: false
                            RejectSHA1SignedCertificates = false,
                            AddAppCertToTrustedStore = true,

                            ApplicationCertificate = new CertificateIdentifier
                            {
                                StoreType = "Directory",
                                StorePath = Path.Combine(basePki, "own"),
                                SubjectName = $"CN={_appName}, O=Controlmes_Agro"
                            },

                            TrustedPeerCertificates = new CertificateTrustList
                            {
                                StoreType = "Directory",
                                StorePath = Path.Combine(basePki, "trusted")
                            },

                            TrustedIssuerCertificates = new CertificateTrustList
                            {
                                StoreType = "Directory",
                                StorePath = Path.Combine(basePki, "issuers")
                            },

                            RejectedCertificateStore = new CertificateTrustList
                            {
                                StoreType = "Directory",
                                StorePath = Path.Combine(basePki, "rejected")
                            }
                        },
                        TransportConfigurations = new TransportConfigurationCollection(),
                        TransportQuotas = new TransportQuotas { OperationTimeout = 15000 },
                        ClientConfiguration = new ClientConfiguration { DefaultSessionTimeout = 60000 },
                        DisableHiResClock = true
                    };

                    await app.ApplicationConfiguration.Validate(ApplicationType.Client);

                    if (app.ApplicationConfiguration.CertificateValidator == null)
                        app.ApplicationConfiguration.CertificateValidator = new CertificateValidator();

                    app.ApplicationConfiguration.CertificateValidator.Update(app.ApplicationConfiguration);
                    app.ApplicationConfiguration.CertificateValidator.CertificateValidation += (s, e) =>
                    {
                        if (e.Error.StatusCode == UaStatusCodes.BadCertificateUntrusted)
                        {
                            L("[WARN] Cert do servidor não confiável — aceitando (TESTE).");
                            e.Accept = true;
                        }
                    };
                }

                // 2) Cert do cliente
                var certOk = await app.CheckApplicationInstanceCertificate(silent: true, minimumKeySize: 2048);
                if (!certOk)
                    throw new Exception("Certificado da aplicação inválido ou não pôde ser criado.");

                try
                {
                    var x509 = await app.ApplicationConfiguration.SecurityConfiguration.ApplicationCertificate.Find(true);
                    if (x509 != null)
                    {
                        L($"[CERT] Subject={x509.Subject}");
                        L($"[CERT] Thumbprint={x509.Thumbprint}");
                        var exportPath = Path.Combine(AppContext.BaseDirectory, "pki", "export", "client.der");
                        Directory.CreateDirectory(Path.GetDirectoryName(exportPath)!);
                        File.WriteAllBytes(exportPath,
                            x509.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Cert));
                        L($"[CERT] Exportado: {exportPath}");
                    }
                }
                catch (Exception exCert)
                {
                    L($"[CERT] Aviso ao exportar: {exCert.Message}");
                }

                // 3) Discovery
                EndpointDescriptionCollection endpoints;
                L($"[INFO] 🔍 GetEndpoints em {serverUrl}");
                try
                {
                    using var dc = DiscoveryClient.Create(endpointUri);
                    endpoints = await Task.Run(() => dc.GetEndpoints(null), ct);
                }
                catch
                {
                    var disc = new Uri($"{endpointUri.Scheme}://{endpointUri.Host}:{endpointUri.Port}/discovery");
                    L($"[WARN] Fallback para {disc}");
                    using var dc2 = DiscoveryClient.Create(disc);
                    endpoints = await Task.Run(() => dc2.GetEndpoints(null), ct);
                }

                if (endpoints == null || endpoints.Count == 0)
                    throw new Exception("Servidor não retornou endpoints.");

                // 4) Ordena por segurança
                var ordered = endpoints
                    .OrderByDescending(e => e.SecurityMode == MessageSecurityMode.SignAndEncrypt)
                    .ThenByDescending(e => e.SecurityMode == MessageSecurityMode.Sign)
                    .ThenByDescending(e => string.Equals(e.SecurityPolicyUri, SecurityPolicies.Basic256Sha256, StringComparison.Ordinal))
                    .ThenByDescending(e => e.SecurityLevel)
                    .ToList();

                Exception? lastEx = null;

                // 5) tenta conectar e encerrar
                foreach (var ep in ordered)
                {
                    ct.ThrowIfCancellationRequested();

                    try
                    {
                        var hasAnonymous = ep.UserIdentityTokens.Any(t => t.TokenType == UserTokenType.Anonymous);
                        var hasUserPass = ep.UserIdentityTokens.Any(t => t.TokenType == UserTokenType.UserName);

                        IUserIdentity identity;
                        if (!string.IsNullOrWhiteSpace(username) &&
                            !string.IsNullOrWhiteSpace(password) && hasUserPass)
                        {
                            identity = new UserIdentity(username, password);
                            result.AuthenticationUsed = "UserName";
                        }
                        else if (hasAnonymous)
                        {
                            identity = new UserIdentity(new AnonymousIdentityToken());
                            result.AuthenticationUsed = "Anonymous";
                        }
                        else if (hasUserPass)
                        {
                            throw new ServiceResultException(UaStatusCodes.BadUserAccessDenied,
                                "Servidor exige UserName/Password e não foram fornecidos.");
                        }
                        else
                        {
                            throw new ServiceResultException(UaStatusCodes.BadUserAccessDenied,
                                "Servidor não oferece método de autenticação compatível.");
                        }

                        L($"[INFO] Conectando: {ep.EndpointUrl} | Mode={ep.SecurityMode} | Policy={ep.SecurityPolicyUri}");

                        var epCfg = EndpointConfiguration.Create(app.ApplicationConfiguration);
                        var configured = new ConfiguredEndpoint(null, ep, epCfg);

                        Session? session = null;
                        try
                        {
                            session = await Session.Create(
                                app.ApplicationConfiguration,
                                configured,
                                updateBeforeConnect: false,
                                sessionName: "OpcUaOneShotSession",
                                sessionTimeout: 30000u,
                                identity: identity,
                                preferredLocales: null,
                                ct: ct
                            );

                            // health-check: lê CurrentTime direto
                            DateTime? currentTimeUtc = null;
                            var dv = session.ReadValue(VariableIds.Server_ServerStatus_CurrentTime);
                            if (StatusCode.IsGood(dv.StatusCode) && dv.Value is DateTime dt)
                                currentTimeUtc = dt.ToUniversalTime();

                            result.Success = true;
                            result.SelectedEndpointUrl = ep.EndpointUrl;
                            result.SecurityPolicy = ep.SecurityPolicyUri;
                            result.SecurityMode = ep.SecurityMode;
                            // infos do servidor a partir do endpoint negociado
                            result.ServerApplicationUri = session.Endpoint?.Server?.ApplicationUri;
                            result.ServerProductUri = session.Endpoint?.Server?.ProductUri;
                            result.ServerCurrentTimeUtc = currentTimeUtc;

                            L("[INFO] ✅ Conectado e verificado. Fechando sessão...");
                            session.Close();
                            session.Dispose();
                            session = null;

                            result.Logs = log.ToArray();
                            return result;
                        }
                        finally
                        {
                            if (session != null)
                            {
                                try { session.Close(); } catch { }
                                try { session.Dispose(); } catch { }
                            }
                        }
                    }
                    catch (ServiceResultException sre)
                    {
                        L($"[ERRO] Endpoint falhou (Mode={ep.SecurityMode}, Policy={ep.SecurityPolicyUri}): {sre.Message}");
                        lastEx = sre;
                    }
                    catch (Exception ex)
                    {
                        L($"[ERRO] Endpoint falhou (Mode={ep.SecurityMode}, Policy={ep.SecurityPolicyUri}): {ex.Message}");
                        lastEx = ex;
                    }
                }

                result.Success = false;
                result.Error = lastEx?.Message ?? "Não foi possível conectar a nenhum endpoint.";
                result.Logs = log.ToArray();
                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Error = ex.Message;
                result.Logs = log.ToArray();
                return result;
            }
        }
    }
}
