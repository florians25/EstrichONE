using System.Threading.Channels;
using EstrichOne.Api.Infrastructure.Modules;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Sync.Exports;

namespace EstrichOne.Api.Modules.Documentation;

/// <summary>Fotos, Videos, Dokumente, Bautagebuch und Prüfungen (Erstbegehung, CM-Messung).</summary>
public sealed class DocumentationModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        // libvips: nur JPEG/PNG/WebP/HEIF-Lader zulassen (SVG, PDF, TIFF … gesperrt).
        Infrastructure.Media.ImageSafety.EnsureHardened();
        services.AddOptions<FileStorageSettings>().Bind(configuration.GetSection(FileStorageSettings.SectionName));
        services.AddSingleton<LocalFileStorage>();
        services.AddSingleton(Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true }));
        services.AddScoped<FileService>();
        services.AddScoped<Organization.Exports.IValueListUsage, FileValueListUsage>();
        services.AddSingleton<MediaOptimizer>();
        services.AddSingleton<StorageOptimizationJob>();
        services.AddHostedService(sp => sp.GetRequiredService<StorageOptimizationJob>());
        services.AddScoped<Exports.IStoredFiles, StoredFiles>();
        services.AddScoped<Exports.IPortalFiles, PortalFiles>();
        services.AddSingleton<AcceptancePortalLinks>();
        services.AddScoped<CustomerAccess.Exports.ICustomerPortalSource, AcceptancePortalSource>();
        services.AddScoped<Exports.IDocumentContents, DocumentContents>();
        services.AddScoped<ApprovalService>();
        services.AddScoped<Exports.IArchivableDocuments, ArchivableDocuments>();
        services.AddScoped(provider => new ReportPhotos(provider.GetRequiredService<LocalFileStorage>(), provider.GetRequiredService<OriginalFiles>(),
            provider.GetRequiredService<ILogger<ReportPhotos>>()));
        services.AddScoped<BauakteReportBuilder>();
        services.AddScoped<DiaryReportBuilder>();
        // Anlageprotokoll nach dem Anlegen einer Bauakte; EstrichOne:CreationProtocol:Worker=false schaltet den Hintergrunddienst ab
        // (Tests steuern den Ablauf selbst).
        services.AddScoped<IBauakteCreated, CreationProtocolScheduler>();
        services.AddSingleton<CreationProtocolJob>();
        if (!string.Equals(configuration["EstrichOne:CreationProtocol:Worker"], "false", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHostedService(provider => provider.GetRequiredService<CreationProtocolJob>());
        }
        services.AddScoped<IBauakteHintSource, DocumentationHints>();
        services.AddHostedService<VariantWorker>();
        services.AddScoped<ISyncOperationHandler, FileSync>();
        services.AddScoped<ISyncEntitySource, FileSource>();
        services.AddScoped<ISyncOperationHandler, SiteRecordSync>();
        services.AddScoped<ISyncEntitySource, DiaryEntrySource>();
        services.AddScoped<ISyncEntitySource, InspectionSource>();
        services.AddScoped<AcceptanceService>();
        services.AddScoped<Exports.IGeneratedDocuments, GeneratedDocuments>();
        services.AddScoped<Exports.IBauakteMailDocuments, BauakteMailDocuments>();
        services.AddScoped<Exports.IMediaPreparation, MediaPreparation>();
        services.AddScoped<ISyncOperationHandler, AcceptanceSync>();
        services.AddScoped<ISyncEntitySource, AcceptanceSource>();
        services.AddScoped<IBauakteHintSource, AcceptanceHints>();

        // Speicher-Auslagerung auf den Storage (Kombiserver/Archivrechner), docs/speicher.md
        services.AddSingleton<OffloadProgress>();
        services.AddSingleton<OffloadCache>();
        services.AddSingleton<ArchiveFileCache>();
        services.AddScoped<OriginalFiles>();
        services.AddScoped<OffloadService>();
        services.AddScoped<Exports.IOffloadHealth, OffloadHealth>();
        services.AddScoped<Exports.IFileArchiveState, OffloadFrozenFiles>();
        services.AddScoped<Backup.Exports.IUpdatablePeerSource, OffloadUpdatablePeers>();
        services.AddSingleton<OffloadWorker>();
        // EstrichOne:Offload:Worker=false schaltet den Hintergrunddienst ab (Tests steuern den Ablauf selbst).
        if (!string.Equals(configuration["EstrichOne:Offload:Worker"], "false", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHostedService(provider => provider.GetRequiredService<OffloadWorker>());
        }
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        FileEndpoints.Map(api);
        StorageEndpoints.Map(api);
        OffloadEndpoints.Map(api);
        SiteRecordEndpoints.Map(api);
        ApprovalEndpoints.Map(api);
        DocumentEndpoints.Map(api);
        BauakteReportEndpoints.Map(api);
        DiaryReportEndpoints.Map(api);
        AcceptanceEndpoints.Map(api);
        CustomerLetterEndpoints.Map(api);
    }
}
