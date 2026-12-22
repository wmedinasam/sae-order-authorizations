namespace SAEOrderAuthorizations.Web.Data.Entities;

// Empresas a las que tiene acceso un usuario (se elige al asignarle el rol). Reemplaza el acceso por rol (ROL_EMPRESA).
public class UsuarioEmpresa
{
    public int UsuarioId { get; set; }
    public int EmpresaId { get; set; }
}
