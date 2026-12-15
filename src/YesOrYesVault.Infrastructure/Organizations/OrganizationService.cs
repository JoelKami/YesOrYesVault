using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Firestore;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Infrastructure.Organizations;

/// <summary>
/// Organizaciones: crear, listar, miembros, invitaciones y concesiones pendientes.
///
/// Membresía (estar en la org) y acceso a bóvedas (tener la clave) son dos capas distintas:
/// la membresía la conceden las reglas de Firestore; el acceso a una bóveda solo lo puede dar
/// alguien que ya tenga su clave, sellando un sobre. Por eso una invitación crea
/// "concesiones pendientes" que el primer admin con acceso cumple al abrir la org.
/// </summary>
public sealed class OrganizationService
{
    public const int MaxInvitationUses = 100;

    private readonly FirestoreClient _db;
    private readonly VaultService _vaults;

    public OrganizationService(FirestoreClient db, VaultService vaults)
    {
        _db = db;
        _vaults = vaults;
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Organizaciones del usuario
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Organizaciones del usuario según su índice de membresías, con el rol actual leído de la org.
    /// Si la membresía ya no existe en la org (fue removido), se limpia del índice.
    /// </summary>
    public async Task<IReadOnlyList<OrgSummary>> ListMyOrganizationsAsync(VaultSession session, CancellationToken ct = default)
    {
        var memberships = await _db.ListAsync(FirestorePaths.Membresias(session.Uid), ct);
        var orgs = new List<OrgSummary>();

        foreach (var membership in memberships)
        {
            string orgId = membership.Id;
            FirestoreDocument? member;
            try
            {
                member = await _db.GetAsync(FirestorePaths.Miembro(orgId, session.Uid), ct);
            }
            catch (FirestoreException e) when (e.IsPermissionDenied)
            {
                member = null; // ya no es miembro: las reglas niegan la lectura
            }

            if (member is null || member.GetBool("activo") != true)
            {
                await TryDeleteAsync(FirestorePaths.Membresia(session.Uid, orgId), ct);
                continue;
            }

            orgs.Add(new OrgSummary(
                orgId,
                membership.GetString("nombre_org") ?? "Organización",
                member.GetString("rol") ?? OrgRoles.Member));
        }

        return orgs.OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// Crea la organización con el usuario como ADMIN (org + miembro + índice en un commit atómico)
    /// y su bóveda "General".
    /// </summary>
    public async Task<OrgSummary> CreateOrganizationAsync(VaultSession session, string name, CancellationToken ct = default)
    {
        name = name.Trim();
        if (name.Length is 0 or > 80) throw new AccountException("El nombre debe tener entre 1 y 80 caracteres.");

        string orgId = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var profile = await RequireProfileAsync(session, ct);

        await _db.CommitAsync(
        [
            new FirestoreWrite.Set(FirestorePaths.Org(orgId), new Dictionary<string, object?>
            {
                ["nombre"] = name,
                ["creado_por"] = session.Uid,
                ["fecha_creacion"] = now
            }) { MustExist = false },

            new FirestoreWrite.Set(FirestorePaths.Miembro(orgId, session.Uid), MemberFields(session, profile, OrgRoles.Admin, now, null))
                { MustExist = false },

            new FirestoreWrite.Set(FirestorePaths.Membresia(session.Uid, orgId), new Dictionary<string, object?>
            {
                ["nombre_org"] = name,
                ["fecha_ingreso"] = now
            }) { MustExist = false }
        ], ct);

        await _vaults.CreateSharedVaultAsync(session, orgId, "General", ct);
        return new OrgSummary(orgId, name, OrgRoles.Admin);
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Miembros
    // ═════════════════════════════════════════════════════════════════════════

    public async Task<IReadOnlyList<OrgMember>> ListMembersAsync(string orgId, CancellationToken ct = default)
    {
        var docs = await _db.ListAsync(FirestorePaths.Miembros(orgId), ct);
        return docs
            .Select(ToMember)
            .OrderByDescending(m => m.IsAdmin)
            .ThenBy(m => m.NombreCompleto, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Cambia el rol de otro miembro. La org nunca se queda sin admins.</summary>
    public async Task SetRoleAsync(VaultSession admin, string orgId, string uid, string rol, CancellationToken ct = default)
    {
        if (uid == admin.Uid) throw new AccountException("No es posible cambiar el rol propio.");

        if (rol == OrgRoles.Member)
        {
            var members = await ListMembersAsync(orgId, ct);
            if (members.Count(m => m.IsAdmin && m.Uid != uid) == 0)
                throw new AccountException("La organización debe conservar al menos un administrador.");
        }

        await _db.UpdateAsync(FirestorePaths.Miembro(orgId, uid), new Dictionary<string, object?> { ["rol"] = rol }, ct);
    }

    /// <summary>
    /// Quita a un miembro: rota la clave de cada bóveda donde estaba (las que el admin puede abrir)
    /// y borra su membresía, su índice y sus concesiones pendientes.
    /// </summary>
    public async Task<MemberRemovalResult> RemoveMemberAsync(
        VaultSession admin, string orgId, string uid, CancellationToken ct = default)
    {
        if (uid == admin.Uid) throw new AccountException("No es posible quitarse a uno mismo de la organización.");

        // Bóvedas visibles para el admin donde también está el miembro → rotar
        var adminVaults = await _db.QueryArrayContainsAsync(
            FirestorePaths.Org(orgId), FirestorePaths.BovedasCompartidasCollection, "miembros", admin.Uid, ct);

        int rotated = 0;
        foreach (var vault in adminVaults.Where(v => v.GetStringList("miembros").Contains(uid)))
        {
            await _vaults.RemoveMemberAsync(admin, orgId, vault.Id, uid, ct);
            rotated++;
        }

        // Las bóvedas donde estaba pero el admin no es miembro no son visibles para él y no se pueden
        // rotar desde aquí; el acceso igual queda bloqueado por las reglas al borrar la membresía.

        var grants = await _db.ListAsync(FirestorePaths.Concesiones(orgId), ct);
        var writes = new List<FirestoreWrite>
        {
            new FirestoreWrite.Delete(FirestorePaths.Miembro(orgId, uid)),
            new FirestoreWrite.Delete(FirestorePaths.Membresia(uid, orgId))
        };
        writes.AddRange(grants
            .Where(g => g.GetString("uid") == uid)
            .Select(g => new FirestoreWrite.Delete($"{FirestorePaths.Concesiones(orgId)}/{g.Id}")));

        await _db.CommitAsync(writes, ct);
        return new MemberRemovalResult(rotated);
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Invitaciones
    // ═════════════════════════════════════════════════════════════════════════

    /// <param name="emailDestino">Si se indica, solo esa cuenta puede usar el código (y se fuerza a 1 uso).</param>
    /// <param name="vaultIds">Bóvedas a las que entrará quien use el código (concesiones pendientes).</param>
    public async Task<OrgInvitation> CreateInvitationAsync(
        VaultSession admin, OrgSummary org, string? emailDestino, int usosMax, TimeSpan validity,
        IReadOnlyList<string> vaultIds, CancellationToken ct = default)
    {
        emailDestino = string.IsNullOrWhiteSpace(emailDestino) ? null : emailDestino.Trim().ToLowerInvariant();
        if (emailDestino is not null) usosMax = 1;
        usosMax = Math.Clamp(usosMax, 1, MaxInvitationUses);

        string code = InvitationCode.Generate();
        string id = InvitationCode.Normalize(code);
        var expira = DateTimeOffset.UtcNow.Add(validity);

        await _db.CreateAsync(FirestorePaths.Invitacion(id), new Dictionary<string, object?>
        {
            ["org_id"] = org.Id,
            ["nombre_org"] = org.Name,
            ["creada_por"] = admin.Uid,
            ["email_destino"] = emailDestino,
            ["usos_max"] = (long)usosMax,
            ["usos"] = 0L,
            ["expira"] = expira,
            ["rol"] = OrgRoles.Member,
            ["bovedas"] = vaultIds.Cast<object?>().ToList(),
            ["fecha_creacion"] = DateTimeOffset.UtcNow
        }, ct);

        return new OrgInvitation(code, org.Id, org.Name, emailDestino, usosMax, 0, expira, vaultIds);
    }

    public async Task<IReadOnlyList<OrgInvitation>> ListInvitationsAsync(string orgId, CancellationToken ct = default)
    {
        var docs = await _db.QueryEqualAsync("", FirestorePaths.InvitacionesCollection, "org_id", orgId, ct);
        return docs.Select(ToInvitation).OrderByDescending(i => i.Expira).ToList();
    }

    public Task RevokeInvitationAsync(string code, CancellationToken ct = default) =>
        _db.DeleteAsync(FirestorePaths.Invitacion(InvitationCode.Normalize(code)), ct);

    /// <summary>Lee la invitación para mostrar a qué organización se va a unir, antes de aceptar.</summary>
    public async Task<OrgInvitation> PreviewInvitationAsync(VaultSession session, string code, CancellationToken ct = default)
    {
        var invitation = ToInvitation(await GetInvitationDocAsync(code, ct));
        ValidateInvitationFor(session, invitation);
        return invitation;
    }

    /// <summary>
    /// Une al usuario a la organización con el código, en un solo commit atómico:
    /// membresía (activa de inmediato) + contador de usos + índice + concesiones pendientes.
    /// </summary>
    public async Task<OrgSummary> AcceptInvitationAsync(VaultSession session, string code, CancellationToken ct = default)
    {
        var doc = await GetInvitationDocAsync(code, ct);
        var invitation = ToInvitation(doc);
        ValidateInvitationFor(session, invitation);

        string orgId = invitation.OrgId;
        if (await _db.GetAsync(FirestorePaths.Membresia(session.Uid, orgId), ct) is not null)
            throw new AccountException($"Ya se es miembro de “{invitation.OrgName}”.");

        var profile = await RequireProfileAsync(session, ct);
        var now = DateTimeOffset.UtcNow;
        string rol = doc.GetString("rol") ?? OrgRoles.Member;

        var writes = new List<FirestoreWrite>
        {
            new FirestoreWrite.Set(FirestorePaths.Miembro(orgId, session.Uid),
                MemberFields(session, profile, rol, now, doc.Id)) { MustExist = false },

            new FirestoreWrite.Set(FirestorePaths.Invitacion(doc.Id),
                new Dictionary<string, object?> { ["usos"] = (long)(invitation.Usos + 1) })
            {
                UpdateMask = ["usos"],
                MustExist = true
            },

            new FirestoreWrite.Set(FirestorePaths.Membresia(session.Uid, orgId), new Dictionary<string, object?>
            {
                ["nombre_org"] = invitation.OrgName,
                ["fecha_ingreso"] = now
            }) { MustExist = false }
        };

        foreach (string vaultId in invitation.VaultIds.Distinct())
        {
            writes.Add(new FirestoreWrite.Set(FirestorePaths.Concesion(orgId, vaultId, session.Uid),
                new Dictionary<string, object?>
                {
                    ["boveda_id"] = vaultId,
                    ["uid"] = session.Uid,
                    ["invitacion"] = doc.Id,
                    ["fecha"] = now
                }) { MustExist = false });
        }

        try
        {
            await _db.CommitAsync(writes, ct);
        }
        catch (FirestoreException e) when (e.IsPermissionDenied || e.IsPreconditionFailed)
        {
            throw new AccountException("El código ya no es válido (caducó, se agotó o alguien lo usó al mismo tiempo). Hay que pedir uno nuevo.");
        }

        return new OrgSummary(orgId, invitation.OrgName, rol);
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Concesiones pendientes
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>Cuántas bóvedas tiene el usuario prometidas pero aún sin sobre (para "Esperando acceso…").</summary>
    public async Task<int> CountMyPendingGrantsAsync(VaultSession session, string orgId, CancellationToken ct = default)
    {
        var docs = await _db.QueryEqualAsync(FirestorePaths.Org(orgId), "concesiones", "uid", session.Uid, ct);
        return docs.Count;
    }

    /// <summary>
    /// Cumple las concesiones pendientes que este admin puede cumplir: para cada una, si es miembro
    /// de la bóveda (tiene su clave), sella el sobre del nuevo miembro y borra la concesión.
    /// Las de bóvedas donde no es miembro se quedan para otro admin. Devuelve cuántas cumplió.
    /// </summary>
    public async Task<int> FulfillPendingGrantsAsync(VaultSession admin, string orgId, CancellationToken ct = default)
    {
        var grants = await _db.ListAsync(FirestorePaths.Concesiones(orgId), ct);
        if (grants.Count == 0) return 0;

        var membersByUid = (await ListMembersAsync(orgId, ct)).ToDictionary(m => m.Uid);
        int fulfilled = 0;

        foreach (var grant in grants)
        {
            string? vaultId = grant.GetString("boveda_id");
            string? uid = grant.GetString("uid");
            string grantPath = $"{FirestorePaths.Concesiones(orgId)}/{grant.Id}";

            if (vaultId is null || uid is null || !membersByUid.TryGetValue(uid, out var member))
            {
                await TryDeleteAsync(grantPath, ct); // concesión inválida o miembro que ya no está
                continue;
            }

            IReadOnlyList<string> vaultMembers;
            try
            {
                vaultMembers = await _vaults.GetMemberUidsAsync(orgId, vaultId, ct);
            }
            catch (Exception e) when (e is AccountException or FirestoreException)
            {
                continue; // la bóveda no existe o este admin no puede leerla
            }

            if (!vaultMembers.Contains(admin.Uid)) continue;    // sin clave: lo cumplirá otro admin

            if (!vaultMembers.Contains(uid))
                await _vaults.AddMemberAsync(admin, orgId, vaultId, member, ct);

            await _db.DeleteAsync(grantPath, ct);
            fulfilled++;
        }

        return fulfilled;
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Internos
    // ═════════════════════════════════════════════════════════════════════════

    private async Task<FirestoreDocument> RequireProfileAsync(VaultSession session, CancellationToken ct) =>
        await _db.GetAsync(FirestorePaths.Usuario(session.Uid), ct)
        ?? throw new AccountException("No se encontró el perfil del usuario.");

    private static Dictionary<string, object?> MemberFields(
        VaultSession session, FirestoreDocument profile, string rol, DateTimeOffset now, string? invitationId)
    {
        var fields = new Dictionary<string, object?>
        {
            ["rol"] = rol,
            ["activo"] = true,
            ["email"] = session.Email,
            ["nombre_completo"] = session.NombreCompleto,
            // Copia exacta de la llave pública del perfil: las reglas exigen que coincidan
            ["public_key"] = profile.GetString("public_key"),
            ["fecha_ingreso"] = now
        };
        if (invitationId is not null) fields["invitacion"] = invitationId;
        return fields;
    }

    private async Task<FirestoreDocument> GetInvitationDocAsync(string code, CancellationToken ct)
    {
        string id;
        try
        {
            id = InvitationCode.Normalize(code);
        }
        catch (FormatException e)
        {
            throw new AccountException(e.Message);
        }

        try
        {
            return await _db.GetAsync(FirestorePaths.Invitacion(id), ct)
                   ?? throw new AccountException("El código de invitación no existe o fue revocado.");
        }
        catch (FirestoreException e) when (e.IsPermissionDenied)
        {
            throw new AccountException("El código de invitación no existe o fue revocado.");
        }
    }

    private static void ValidateInvitationFor(VaultSession session, OrgInvitation invitation)
    {
        if (invitation.IsExpired) throw new AccountException("El código de invitación ya caducó.");
        if (invitation.IsExhausted) throw new AccountException("El código de invitación ya se usó el máximo de veces.");
        if (invitation.EmailDestino is not null &&
            !string.Equals(invitation.EmailDestino, session.Email, StringComparison.OrdinalIgnoreCase))
            throw new AccountException("Este código de invitación es para otra cuenta de correo.");
    }

    private async Task TryDeleteAsync(string path, CancellationToken ct)
    {
        try
        {
            await _db.DeleteAsync(path, ct);
        }
        catch (FirestoreException)
        {
            // limpieza oportunista: si falla no bloquea nada
        }
    }

    private static OrgMember ToMember(FirestoreDocument doc) => new(
        doc.Id,
        doc.GetString("email") ?? "",
        doc.GetString("nombre_completo") ?? "",
        doc.GetString("rol") ?? OrgRoles.Member,
        doc.GetBool("activo") == true,
        doc.GetString("public_key") ?? "");

    private static OrgInvitation ToInvitation(FirestoreDocument doc) => new(
        InvitationCode.Format(doc.Id),
        doc.GetString("org_id") ?? "",
        doc.GetString("nombre_org") ?? "Organización",
        doc.GetString("email_destino"),
        (int)(doc.GetLong("usos_max") ?? 1),
        (int)(doc.GetLong("usos") ?? 0),
        doc.GetTimestamp("expira") ?? DateTimeOffset.MinValue,
        doc.GetStringList("bovedas"));
}
