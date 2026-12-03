using System;

namespace SS3D.Attributes
{
    /// <summary>The server-side check that protects a ServerRpc a client could abuse. See <see cref="AuthorityCheckAttribute"/>.</summary>
    public enum AuthorityKind
    {
        /// <summary>The server returns unless the caller is an administrator.</summary>
        Admin,
        /// <summary><c>MapEditorPermissions.TryAuthorize</c>: admin, or a non-Restricted player on <c>-sandbox</c>.</summary>
        MapEditorPermission,
        /// <summary>The server checks that the caller owns the object argument (or that it belongs to the caller's body).</summary>
        OwnerOfArgument,
        /// <summary>The server acts only on the caller's own connection, player or body; arguments are intent.</summary>
        ServerDerived,
        /// <summary>Answers the caller and changes no game state.</summary>
        ReadOnly,
        /// <summary>The server re-runs the gameplay rule (range, line of sight, <c>CanInteract</c>) against its own copy of the caller's body.</summary>
        Revalidated,
        /// <summary>The caller must be a registered viewer of the interface, which it became through a range-checked interaction.</summary>
        Viewer,
        /// <summary>Checks the caller's role against the command's access level. Owned by the console rework (tech-debt paydown Decision 12).</summary>
        ConsoleAccessLevel,
        /// <summary>The RPC lives on an object no client owns, so <c>RequireOwnership</c> rejects every client call.</summary>
        NoClientOwner,
        /// <summary>Known hole. Only tech-debt Phase 1 items may hold this, and they remove it; guardrail G1 fails on any other.</summary>
        Unchecked,
    }

    /// <summary>
    /// Names the check that protects a ServerRpc any client may call (<c>RequireOwnership = false</c>) or one that takes a
    /// position, rotation or object reference from the client. Analyzer rule SS3D0002 makes it a compile error to leave it
    /// off; guardrail G1 (<c>ServerRpcAuthorityAuditTests</c>) re-checks the same scope by reflection.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, Inherited = false, AllowMultiple = false)]
    public sealed class AuthorityCheckAttribute : Attribute
    {
        public AuthorityCheckAttribute(AuthorityKind kind, string reason = null)
        {
            Kind = kind;
            Reason = reason;
        }

        public AuthorityKind Kind { get; }

        /// <summary>How the check works where the kind alone doesn't say.</summary>
        public string Reason { get; }
    }
}
