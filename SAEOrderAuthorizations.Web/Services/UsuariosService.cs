using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SAEOrderAuthorizations.Web.Data;
using SAEOrderAuthorizations.Web.Data.Entities;

namespace SAEOrderAuthorizations.Web.Services;

// Módulo Usuarios: solo create/update y soft delete (Estado). Un único rol por usuario.
public class UsuariosService(IDbContextFactory<AppDbContext> dbFactory, LicenciaService licencia)
{
    private static readonly ResultadoOperacion SinPermiso = new(false, "Solo un administrador puede gestionar usuarios.");

    public async Task<List<UsuarioFila>> ListarAsync(ClaimsPrincipal actor, bool incluirInactivos)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!actor.EsAdministrador()) return new();

        return await db.Usuarios
            .Where(u => incluirInactivos || u.Estado)
            .OrderBy(u => u.NickName)
            .Select(u => new UsuarioFila(u.Id, u.FullName, u.NickName, u.Email,
                db.Roles.Where(r => r.Id == u.RolId).Select(r => r.Nombre).FirstOrDefault(), u.Estado))
            .ToListAsync();
    }

    // Roles activos más el actual del usuario (si está inactivo) para que el select lo muestre.
    public async Task<List<Rol>> RolesAsignablesAsync(ClaimsPrincipal actor, int rolActual)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!actor.EsAdministrador()) return new();

        return await db.Roles
            .Where(r => r.Estado == true || r.Id == rolActual)
            .OrderBy(r => r.Id)
            .ToListAsync();
    }

    // Devuelve los datos sin la contraseña: el formulario de edición nunca la muestra.
    public async Task<UsuarioDatos?> ObtenerAsync(ClaimsPrincipal actor, int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!actor.EsAdministrador()) return null;

        var datos = await db.Usuarios.AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new UsuarioDatos
            {
                FullName = u.FullName ?? string.Empty,
                NickName = u.NickName ?? string.Empty,
                Email = u.Email,
                SendMail = u.SendMail ?? false,
                RolId = u.RolId ?? 0,
                Estado = u.Estado
            })
            .FirstOrDefaultAsync();
        if (datos is null) return null;

        datos.EmpresaIds = await db.UsuariosEmpresa.AsNoTracking()
            .Where(ue => ue.UsuarioId == id)
            .Select(ue => ue.EmpresaId)
            .ToListAsync();
        return datos;
    }

    // Empresas activas para el formulario de usuario (el administrador las elige al asignar un rol).
    public async Task<List<EmpresaOpcion>> EmpresasAsignablesAsync(ClaimsPrincipal actor)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!actor.EsAdministrador()) return new();

        return await db.Empresas.AsNoTracking()
            .Where(e => e.Estado == true)
            .OrderBy(e => e.Nombre)
            .Select(e => new EmpresaOpcion(e.Id, e.Nombre!.Trim()))
            .ToListAsync();
    }

    public async Task<ResultadoOperacion> GuardarAsync(ClaimsPrincipal actor, int? id, UsuarioDatos datos)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!actor.EsAdministrador()) return SinPermiso;
        if (await licencia.MotivoBloqueoEscrituraAsync() is { } bloqueo) return new(false, bloqueo);
        if (id is null && datos.Estado && await licencia.MotivoLimiteAsync(LimiteLicencia.Usuarios) is { } limite)
            return new(false, limite);

        var nombre = datos.FullName.Trim();
        var nick = datos.NickName.Trim();
        var email = string.IsNullOrWhiteSpace(datos.Email) ? null : datos.Email.Trim();
        // En edición, contraseña en blanco = conservar la actual. Nunca se registra en logs.
        var clave = string.IsNullOrWhiteSpace(datos.Password) ? null : datos.Password;

        if (nombre.Length is 0 or > 50) return new(false, "El nombre es obligatorio (máximo 50 caracteres).");
        if (nick.Length is 0 or > 15) return new(false, "El nick es obligatorio (máximo 15 caracteres).");
        if (id is null && clave is null) return new(false, "La contraseña es obligatoria al crear el usuario.");
        if (clave?.Length > 50) return new(false, "La contraseña no puede exceder 50 caracteres.");
        if (email is not null && (email.Length > 50 || !new EmailAddressAttribute().IsValid(email)))
            return new(false, "El correo no es válido (máximo 50 caracteres).");

        var empresaIds = datos.EmpresaIds.Distinct().ToList();
        // Un rol de administrador tiene acceso a todas las empresas: no se exige asignar ninguna.
        var esAdmin = await db.Roles.AnyAsync(r => r.Id == datos.RolId && r.EsAdministrador == true);
        if (!esAdmin && empresaIds.Count == 0)
            return new(false, "Asigna al menos una empresa al usuario.");
        if (await db.Empresas.CountAsync(e => e.Estado == true && empresaIds.Contains(e.Id)) != empresaIds.Count)
            return new(false, "Alguna de las empresas no existe o está inactiva.");

        // Serializable: las comprobaciones de nick y de administradores no pueden colarse entre dos peticiones.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        if (!await RolActivoAsync(db, datos.RolId))
            return new(false, "El rol seleccionado no existe o está inactivo.");

        var nickMinusculas = nick.ToLowerInvariant();
        if (await db.Usuarios.AnyAsync(u => u.Id != (id ?? 0) && u.NickName!.ToLower() == nickMinusculas))
            return new(false, "Ya existe un usuario con ese nick.");

        Usuario? nuevo = null;
        if (id is null)
        {
            nuevo = new Usuario
            {
                FullName = nombre,
                NickName = nick,
                Password = clave,
                Email = email,
                SendMail = datos.SendMail,
                RolId = datos.RolId,
                Estado = datos.Estado,
                ActivatedDate = DateTime.Now,
                UserActivates = actor.IdUsuario()
            };
            db.Usuarios.Add(nuevo);
        }
        else
        {
            var u = await db.Usuarios.FirstOrDefaultAsync(x => x.Id == id);
            if (u is null) return new(false, "El usuario no existe.");

            var error = await ErrorCambioAsync(db, actor, u, datos.Estado, datos.RolId);
            if (error is not null) return new(false, error);

            // Reactivar desde la edición también cuenta contra el límite de la licencia.
            if (datos.Estado && !u.Estado && await licencia.MotivoLimiteAsync(LimiteLicencia.Usuarios) is { } limiteEdicion)
                return new(false, limiteEdicion);

            u.FullName = nombre;
            u.NickName = nick;
            u.Email = email;
            u.SendMail = datos.SendMail;
            u.RolId = datos.RolId;
            u.Estado = datos.Estado;
            if (clave is not null) u.Password = clave;
        }

        await db.SaveChangesAsync();

        // Empresas del usuario: se reemplazan sus filas de la relación. Es una tabla de asignación, no una baja.
        var usuarioId = nuevo?.Id ?? id!.Value;
        await db.UsuariosEmpresa.Where(ue => ue.UsuarioId == usuarioId).ExecuteDeleteAsync();
        db.UsuariosEmpresa.AddRange(empresaIds.Select(e => new UsuarioEmpresa { UsuarioId = usuarioId, EmpresaId = e }));
        await db.SaveChangesAsync();

        await tx.CommitAsync();
        return new(true, id is null ? "Usuario creado." : "Usuario actualizado.");
    }

    public async Task<ResultadoOperacion> CambiarEstadoAsync(ClaimsPrincipal actor, int id, bool activo)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!actor.EsAdministrador()) return SinPermiso;
        if (await licencia.MotivoBloqueoEscrituraAsync() is { } bloqueo) return new(false, bloqueo);
        if (activo && await licencia.MotivoLimiteAsync(LimiteLicencia.Usuarios) is { } limite) return new(false, limite);

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var u = await db.Usuarios.FirstOrDefaultAsync(x => x.Id == id);
        if (u is null) return new(false, "El usuario no existe.");

        if (activo && !await RolActivoAsync(db, u.RolId ?? 0))
            return new(false, "El rol del usuario está inactivo; asígnale un rol activo antes de reactivarlo.");

        var error = await ErrorCambioAsync(db, actor, u, activo, u.RolId ?? 0);
        if (error is not null) return new(false, error);

        u.Estado = activo;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new(true, activo ? "Usuario reactivado." : "Usuario desactivado.");
    }

    // Salvaguardas de servidor: no desactivarse a uno mismo y no dejar el sistema sin administradores activos.
    private static async Task<string?> ErrorCambioAsync(AppDbContext db, ClaimsPrincipal actor, Usuario u, bool estadoNuevo, int rolNuevo)
    {
        if (!estadoNuevo && u.Id == actor.IdUsuario())
            return "No puedes desactivarte a ti mismo.";

        var eraAdmin = await AdministradoresActivos(db).AnyAsync(a => a.Id == u.Id);
        var seraAdmin = estadoNuevo && await db.Roles.AnyAsync(r => r.Id == rolNuevo && r.EsAdministrador == true && r.Estado == true);
        if (eraAdmin && !seraAdmin && !await AdministradoresActivos(db).AnyAsync(a => a.Id != u.Id))
            return "No puedes desactivar ni quitar el rol de administrador al último administrador activo.";

        return null;
    }

    private static Task<bool> RolActivoAsync(AppDbContext db, int rolId) =>
        db.Roles.AnyAsync(r => r.Id == rolId && r.Estado == true);

    // Usuarios activos cuyo rol es administrador y está activo (mismo criterio que el login).
    private static IQueryable<Usuario> AdministradoresActivos(AppDbContext db) =>
        db.Usuarios.Where(u => u.Estado && db.Roles.Any(r => r.Id == u.RolId && r.EsAdministrador == true && r.Estado == true));
}

public record UsuarioFila(int Id, string? FullName, string? NickName, string? Email, string? Rol, bool Estado);

public class UsuarioDatos
{
    [Required(ErrorMessage = "El nombre es obligatorio."), StringLength(50, ErrorMessage = "Máximo 50 caracteres.")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "El nick es obligatorio."), StringLength(15, ErrorMessage = "Máximo 15 caracteres.")]
    public string NickName { get; set; } = string.Empty;

    // Texto en claro (deuda temporal documentada en CLAUDE.md). Solo entra por formulario; nunca sale.
    [StringLength(50, ErrorMessage = "Máximo 50 caracteres.")]
    public string? Password { get; set; }

    [EmailAddress(ErrorMessage = "Correo no válido."), StringLength(50, ErrorMessage = "Máximo 50 caracteres.")]
    public string? Email { get; set; }

    public bool SendMail { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Selecciona un rol.")]
    public int RolId { get; set; }

    // Empresas a las que tendrá acceso (obligatorio al asignar un rol). No es parte de la validación por atributos.
    public List<int> EmpresaIds { get; set; } = new();

    public bool Estado { get; set; } = true;
}

// Empresa activa que puede asignarse a un usuario.
public record EmpresaOpcion(int Id, string Nombre);
