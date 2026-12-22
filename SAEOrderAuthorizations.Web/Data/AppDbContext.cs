using Microsoft.EntityFrameworkCore;
using SAEOrderAuthorizations.Web.Data.Entities;

namespace SAEOrderAuthorizations.Web.Data;

// Mapeo a las tablas legacy de ORDENES_COMPRA (ver ORD_SAE/SCRIPTS/Script Master MultiEmpresas.sql).
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Empresa> Empresas => Set<Empresa>();
    public DbSet<Rol> Roles => Set<Rol>();
    public DbSet<RolEmpresa> RolesEmpresa => Set<RolEmpresa>();
    public DbSet<UsuarioEmpresa> UsuariosEmpresa => Set<UsuarioEmpresa>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Configuracion> Configuraciones => Set<Configuracion>();
    public DbSet<OrdenCompra> OrdenesCompra => Set<OrdenCompra>();
    public DbSet<BitacoraEntrada> Bitacora => Set<BitacoraEntrada>();
    public DbSet<OrdenBloqueo> Bloqueos => Set<OrdenBloqueo>();
    public DbSet<Marca> Marcas => Set<Marca>();
    public DbSet<Licencia> Licencias => Set<Licencia>();
    public DbSet<InstalacionLicencia> Instalaciones => Set<InstalacionLicencia>();
    public DbSet<ReglaAprobacion> ReglasAprobacion => Set<ReglaAprobacion>();
    public DbSet<SolicitudAprobacion> SolicitudesAprobacion => Set<SolicitudAprobacion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Licencia>(e =>
        {
            e.ToTable("WIS_LICENCIA");
            e.Property(x => x.Cliente).HasMaxLength(100);
            e.Property(x => x.Plan).HasMaxLength(10);
            e.Property(x => x.Edicion).HasMaxLength(20);
            e.Property(x => x.Archivo).HasColumnType("varbinary(max)");
            // Una misma licencia no puede instalarse dos veces con el mismo serial.
            e.HasIndex(x => new { x.LicenseId, x.Serial }).IsUnique();
        });

        modelBuilder.Entity<InstalacionLicencia>(e =>
        {
            e.ToTable("WIS_LICENCIA_INSTALACION");
        });

        modelBuilder.Entity<Marca>(e =>
        {
            e.ToTable("WIS_BRANDING");
            e.HasKey(x => x.Slot);
            e.Property(x => x.Slot).HasMaxLength(20);
            e.Property(x => x.Contenido).HasColumnType("varbinary(max)");
            e.Property(x => x.TipoMime).HasMaxLength(50);
            e.Property(x => x.NombreArchivo).HasMaxLength(255);
            e.Property(x => x.Estado).HasDefaultValue(true);
        });

        modelBuilder.Entity<Empresa>(e =>
        {
            e.ToTable("EMPRESA");
            e.Property(x => x.Nombre).HasMaxLength(50);
            e.Property(x => x.Direccion).HasMaxLength(50);
            e.Property(x => x.DbSae).HasColumnName("DB_SAE").HasMaxLength(50);
            e.Property(x => x.Sufijo).HasMaxLength(10);
        });

        modelBuilder.Entity<Rol>(e =>
        {
            e.ToTable("ROL");
            e.Property(x => x.Nombre).HasMaxLength(50);
            e.Property(x => x.Descripcion).HasMaxLength(50);
            e.Property(x => x.EsAdministrador).HasColumnName("EsAdministrador");
        });

        // Legacy no define clave primaria en ROL_EMPRESA; se usa la pareja como clave compuesta.
        modelBuilder.Entity<RolEmpresa>(e =>
        {
            e.ToTable("ROL_EMPRESA");
            e.HasKey(x => new { x.RolId, x.EmpresaId });
        });

        modelBuilder.Entity<UsuarioEmpresa>(e =>
        {
            e.ToTable("WIS_USER_EMPRESA");
            e.HasKey(x => new { x.UsuarioId, x.EmpresaId });
        });

        modelBuilder.Entity<Usuario>(e =>
        {
            e.ToTable("WIS_USER");
            e.Property(x => x.FullName).HasColumnName("FULL_NAME").HasMaxLength(50);
            e.Property(x => x.NickName).HasColumnName("NICK_NAME").HasMaxLength(15);
            e.Property(x => x.Password).HasColumnName("PASSWORD").HasMaxLength(50);
            e.Property(x => x.Email).HasColumnName("EMAIL").HasMaxLength(50);
            e.Property(x => x.SendMail).HasColumnName("SEND_MAIL");
            e.Property(x => x.RolId).HasColumnName("ROL_ID");
            e.Property(x => x.ActivatedDate).HasColumnName("ACTIVATED_DATE");
            e.Property(x => x.UserActivates).HasColumnName("USER_ACTIVATES");
            e.Property(x => x.Estado).HasColumnName("ESTADO").HasDefaultValue(true);
            // Contraseña en claro (temporal). El script maestro traía el cifrado AES legacy.
        });

        modelBuilder.Entity<Configuracion>(e =>
        {
            e.ToTable("WIS_CONFIGURATION");
            e.Property(x => x.Key).HasColumnName("KEY").HasMaxLength(25);
            e.Property(x => x.Value).HasColumnName("VALUE").HasColumnType("nvarchar(max)");
            e.Property(x => x.Estado).HasColumnName("ESTADO").HasDefaultValue(true);
        });

        modelBuilder.Entity<OrdenCompra>(e =>
        {
            e.ToTable("WIS_Orders");
            e.Property(x => x.IdOrder).HasMaxLength(20).IsRequired();
            e.Property(x => x.IdSupplier).HasMaxLength(10).IsRequired();
            e.Property(x => x.Status).HasMaxLength(1).IsRequired();
            e.Property(x => x.Total).IsRequired();
            e.Property(x => x.OrdDate).IsRequired();
        });

        modelBuilder.Entity<OrdenBloqueo>(e =>
        {
            e.ToTable("WIS_ORDER_LOCK");
            e.Property(x => x.IdOrder).HasMaxLength(25).IsRequired();
            // El índice único es lo que hace atómica la reserva entre aprobadores concurrentes.
            e.HasIndex(x => new { x.EmpresaId, x.IdOrder }).IsUnique();
        });

        modelBuilder.Entity<ReglaAprobacion>(e =>
        {
            e.ToTable("WIS_APPROVAL_MATRIX");
            e.Property(x => x.MontoDesde).HasColumnType("decimal(18,2)");
            e.Property(x => x.MontoHasta).HasColumnType("decimal(18,2)");
            e.Property(x => x.Destinatarios).HasMaxLength(500).IsRequired();
            e.Property(x => x.Copias).HasMaxLength(500);
            e.Property(x => x.Estado).HasDefaultValue(true);
        });

        modelBuilder.Entity<SolicitudAprobacion>(e =>
        {
            e.ToTable("WIS_APPROVAL_REQUEST");
            e.Property(x => x.IdOrder).HasMaxLength(25).IsRequired();
            e.Property(x => x.Error).HasMaxLength(500);
            // El índice único impide que una orden tenga dos solicitudes, aunque dos ciclos se crucen.
            e.HasIndex(x => new { x.EmpresaId, x.IdOrder }).IsUnique();
        });

        modelBuilder.Entity<BitacoraEntrada>(e =>
        {
            e.ToTable("WIS_WorkLog");
            e.Property(x => x.CorrelatorId).HasMaxLength(250).IsRequired();
            e.Property(x => x.IdOrder).HasMaxLength(25).IsRequired();
            e.Property(x => x.Descr).HasMaxLength(250).IsRequired();
            e.Property(x => x.UserId).HasMaxLength(50).IsRequired();
            e.Property(x => x.IdSupplier).HasColumnType("nchar(10)");
            e.Property(x => x.LogDate).IsRequired();
        });
    }
}
