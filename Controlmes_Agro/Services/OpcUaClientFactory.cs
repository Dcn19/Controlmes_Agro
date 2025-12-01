// Services/OpcUaClientFactory.cs
using System;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Configuration;

namespace Controlmes_Agro.OpcUa
{
    public sealed class OpcUaClientOptions
    {
        public string ApplicationName { get; set; } = "Controlmes_Agro.PersistentClient";
        public string PkiRootPath { get; set; } = Path.Combine(AppContext.BaseDirectory, "pki");
        public bool AutoAcceptUntrustedCertificates { get; set; } = true;  // PROD: false
        public bool RejectSha1 { get; set; } = false;                      // PROD: true
        public int OperationTimeoutMs { get; set; } = 15000;
        public int DefaultSessionTimeoutMs { get; set; } = 120_000;        // ← int (antes era uint)
    }

    /// <summary>Fábrica singleton de ApplicationConfiguration/EndpointConfiguration para reuso entre sessões.</summary>
    public sealed class OpcUaClientFactory
    {
        private readonly OpcUaClientOptions _options;
        private readonly SemaphoreSlim _initLock = new(1, 1);
        private ApplicationConfiguration? _appConfig;
        private EndpointConfiguration? _endpointConfig;

        public OpcUaClientFactory(OpcUaClientOptions options)
        {
            _options = options ?? new OpcUaClientOptions();
        }

        public async Task<ApplicationConfiguration> GetApplicationConfigurationAsync(CancellationToken ct = default)
        {
            if (_appConfig != null) return _appConfig;

            await _initLock.WaitAsync(ct);
            try
            {
                if (_appConfig != null) return _appConfig;

                var basePki = _options.PkiRootPath;
                Directory.CreateDirectory(Path.Combine(basePki, "own"));
                Directory.CreateDirectory(Path.Combine(basePki, "trusted"));
                Directory.CreateDirectory(Path.Combine(basePki, "rejected"));
                Directory.CreateDirectory(Path.Combine(basePki, "issuers"));
                Directory.CreateDirectory(Path.Combine(basePki, "issuers", "crl"));
                Directory.CreateDirectory(Path.Combine(basePki, "export"));

                var cfg = new ApplicationConfiguration
                {
                    ApplicationName = _options.ApplicationName,
                    ApplicationType = ApplicationType.Client,
                    ApplicationUri = $"urn:{Utils.GetHostName()}:{_options.ApplicationName}",
                    SecurityConfiguration = new SecurityConfiguration
                    {
                        AutoAcceptUntrustedCertificates = _options.AutoAcceptUntrustedCertificates,
                        RejectSHA1SignedCertificates = _options.RejectSha1,
                        AddAppCertToTrustedStore = true,
                        ApplicationCertificate = new CertificateIdentifier
                        {
                            StoreType = "Directory",
                            StorePath = Path.Combine(basePki, "own"),
                            SubjectName = $"CN={_options.ApplicationName}, O=Controlmes_Agro"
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
                    TransportQuotas = new TransportQuotas { OperationTimeout = _options.OperationTimeoutMs },
                    ClientConfiguration = new ClientConfiguration { DefaultSessionTimeout = _options.DefaultSessionTimeoutMs },
                    DisableHiResClock = true
                };

                await cfg.Validate(ApplicationType.Client);

                // Cert validator
                if (cfg.CertificateValidator == null)
                    cfg.CertificateValidator = new CertificateValidator();
                cfg.CertificateValidator.Update(cfg);
                cfg.CertificateValidator.CertificateValidation += (s, e) =>
                {
                    // Evita ambiguidade: usa OPC UA StatusCodes explicitamente
                    if (e.Error.StatusCode == Opc.Ua.StatusCodes.BadCertificateUntrusted &&
                        _options.AutoAcceptUntrustedCertificates)
                    {
                        e.Accept = true;
                    }
                };

                // Gera/valida cert da app
                var app = new ApplicationInstance
                {
                    ApplicationName = cfg.ApplicationName,
                    ApplicationType = ApplicationType.Client,
                    ApplicationConfiguration = cfg
                };

                var certOk = await app.CheckApplicationInstanceCertificate(silent: true, minimumKeySize: 2048);
                if (!certOk)
                    throw new Exception("Certificado da aplicação inválido.");

                // Exporta client cert (útil para confiar no servidor)
                try
                {
                    var x509 = await cfg.SecurityConfiguration.ApplicationCertificate.Find(true);
                    if (x509 != null)
                    {
                        var exportPath = Path.Combine(basePki, "export", "client.der");
                        Directory.CreateDirectory(Path.GetDirectoryName(exportPath)!);
                        File.WriteAllBytes(exportPath, x509.Export(X509ContentType.Cert));
                    }
                }
                catch { /* ignore export errors */ }

                _appConfig = cfg;
                _endpointConfig = EndpointConfiguration.Create(cfg);
                return _appConfig!;
            }
            finally
            {
                _initLock.Release();
            }
        }

        public async Task<EndpointConfiguration> GetEndpointConfigurationAsync(CancellationToken ct = default)
        {
            if (_endpointConfig != null) return _endpointConfig!;
            await GetApplicationConfigurationAsync(ct);
            return _endpointConfig!;
        }
    }
}
