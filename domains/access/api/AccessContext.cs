using Microsoft.EntityFrameworkCore;
using Tsr.Shared.Api;

namespace Tsr.Access.Api;

/// <summary>
/// access's tables, schema "access": the roles, the permission catalog, what each role grants, named grants to
/// one user, each user's role, the class access rules, and the teams with their members and changes. Column names follow PHP's, so the data move is a copy.
/// </summary>
internal sealed class AccessContext(DbContextOptions<AccessContext> options) : TsrDbContext(options, SchemaName)
{
    public const string SchemaName = "access";

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<PermissionEntry> Permissions => Set<PermissionEntry>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<UserPermission> UserPermissions => Set<UserPermission>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<ClassAccessRule> ClassAccessRules => Set<ClassAccessRule>();

    public DbSet<ClassAccessRuleCondition> ClassAccessRuleConditions => Set<ClassAccessRuleCondition>();

    public DbSet<Team> Teams => Set<Team>();

    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();

    public DbSet<TeamChange> TeamChanges => Set<TeamChange>();

    public DbSet<TeamGroup> TeamGroups => Set<TeamGroup>();

    public DbSet<TeamGroupTeam> TeamGroupTeams => Set<TeamGroupTeam>();

    public DbSet<TeamStandIn> TeamStandIns => Set<TeamStandIn>();

    public DbSet<TeamGroupChange> TeamGroupChanges => Set<TeamGroupChange>();

    protected override void Configure(ModelBuilder modelBuilder)
    {
        ConfigureTeams(modelBuilder);

        modelBuilder.Entity<Role>(role =>
        {
            role.Property(r => r.Id).ValueGeneratedNever();
            role.Property(r => r.Name).HasMaxLength(30);
        });

        modelBuilder.Entity<PermissionEntry>(entry =>
        {
            entry.ToTable("permissions");
            entry.HasKey(p => p.Name);
            entry.Property(p => p.Name).HasMaxLength(100);
            entry.Property(p => p.Description).HasMaxLength(255);
        });

        modelBuilder.Entity<RolePermission>(grant =>
        {
            grant.Property(g => g.RoleId).HasColumnName("roleid");
            grant.Property(g => g.Permission).HasMaxLength(100);
            grant.HasKey(g => new { g.RoleId, g.Permission });
            grant.HasOne<PermissionEntry>().WithMany().HasForeignKey(g => g.Permission).OnDelete(DeleteBehavior.Restrict);
            grant.HasOne<Role>().WithMany().HasForeignKey(g => g.RoleId).OnDelete(DeleteBehavior.Restrict);
        });

        // user_id is a plain id: another domain's table is never referenced by a foreign key (domains/CLAUDE.md).
        modelBuilder.Entity<UserPermission>(grant =>
        {
            grant.Property(g => g.Permission).HasMaxLength(100);
            grant.Property(g => g.Reason).HasMaxLength(300);
            grant.Property(g => g.RevokeReason).HasMaxLength(300);
            grant.Property(g => g.GrantedAt).HasDefaultValueSql("now()");
            grant.HasIndex(g => new { g.UserId, g.Permission }).HasDatabaseName("idx_user_permissions_user");
            grant.HasOne<PermissionEntry>().WithMany().HasForeignKey(g => g.Permission).OnDelete(DeleteBehavior.Restrict);
        });

        // One row per user whose role is not 0 (a member). user_id is a plain id; no foreign key to identity.
        modelBuilder.Entity<UserRole>(userRole =>
        {
            userRole.HasKey(u => u.UserId);
            userRole.Property(u => u.UserId).ValueGeneratedNever();
            userRole.Property(u => u.RoleId).HasColumnName("roleid");
            userRole.HasOne<Role>().WithMany().HasForeignKey(u => u.RoleId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ClassAccessRule>(rule =>
        {
            rule.Property(r => r.Note).HasMaxLength(255);
            rule.Property(r => r.Reason).HasMaxLength(300);
            rule.Property(r => r.RevokeReason).HasMaxLength(300);
            rule.Property(r => r.CreatedAt).HasDefaultValueSql("now()");
            rule.HasIndex(r => r.Token).HasDatabaseName("idx_class_access_rules_token");
            rule.ToTable(t => t.HasCheckConstraint("ck_class_access_rules_gender", "gender in (1, 2)"));
        });

        modelBuilder.Entity<ClassAccessRuleCondition>(condition =>
        {
            condition.Property(c => c.Field).HasMaxLength(20);
            condition.Property(c => c.Value).HasMaxLength(300);
            condition.HasOne<ClassAccessRule>().WithMany().HasForeignKey(c => c.RuleId).OnDelete(DeleteBehavior.Restrict);
            condition.HasIndex(c => c.RuleId).HasDatabaseName("idx_class_access_rule_conditions_rule");
            condition.ToTable(t =>
            {
                t.HasCheckConstraint("ck_class_access_rule_conditions_field", "field in ('city', 'country', 'level', 'tag')");
                t.HasCheckConstraint(
                    "ck_class_access_rule_conditions_value",
                    "(field = 'level' and level_id is not null and value is null) or (field <> 'level' and value is not null and level_id is null)");
            });
        });
    }

    // *_by are user ids and token a member number: another domain's table is never referenced by a foreign key.
    private static void ConfigureTeams(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Team>(team =>
        {
            team.Property(t => t.Name).HasMaxLength(100);
            team.Property(t => t.CreatedAt).HasDefaultValueSql("now()");
            team.ToTable(t =>
            {
                t.HasCheckConstraint("ck_teams_gender", "gender in (1, 2)");
                t.HasCheckConstraint("ck_teams_name_filled", "name <> ''");
            });
        });

        // A membership is a row that ends (ended_at), never one that is deleted, but for the deletion of an account.
        modelBuilder.Entity<TeamMember>(member =>
        {
            member.Property(m => m.Position).HasMaxLength(20);
            member.Property(m => m.AddedAt).HasDefaultValueSql("now()");
            member.HasOne<Team>().WithMany().HasForeignKey(m => m.TeamId).OnDelete(DeleteBehavior.Restrict);
            member.HasIndex(m => new { m.TeamId, m.Token }).IsUnique().HasFilter("ended_at is null").HasDatabaseName("uq_team_members_live");
            member.HasIndex(m => m.TeamId).HasDatabaseName("idx_team_members_team");
            member.HasIndex(m => m.Token).HasDatabaseName("idx_team_members_token");
            member.ToTable(t => t.HasCheckConstraint("ck_team_members_position", "position in ('coordinator', 'data_administrator', 'member')"));
        });

        modelBuilder.Entity<TeamChange>(change =>
        {
            change.Property(c => c.Change).HasMaxLength(20);
            change.Property(c => c.OldValue).HasMaxLength(100);
            change.Property(c => c.NewValue).HasMaxLength(100);
            change.Property(c => c.ChangedAt).HasDefaultValueSql("now()");
            change.HasOne<Team>().WithMany().HasForeignKey(c => c.TeamId).OnDelete(DeleteBehavior.Restrict);
            change.HasIndex(c => c.TeamId).HasDatabaseName("idx_team_changes_team");
            change.HasIndex(c => c.Token).HasDatabaseName("idx_team_changes_token");
            change.HasIndex(c => c.ForToken).HasDatabaseName("idx_team_changes_for_token");
            change.ToTable(t => t.HasCheckConstraint(
                "ck_team_changes_change",
                "change in ('created', 'renamed', 'gender_changed', 'closed', 'member_added', 'position_changed', 'member_removed', 'stand_in_set', 'stand_in_removed')"));
        });

        // A coordinator has at most one stand-in in a team at a time.
        modelBuilder.Entity<TeamStandIn>(standIn =>
        {
            standIn.Property(s => s.AddedAt).HasDefaultValueSql("now()");
            standIn.HasOne<Team>().WithMany().HasForeignKey(s => s.TeamId).OnDelete(DeleteBehavior.Restrict);
            standIn.HasIndex(s => new { s.TeamId, s.CoordinatorToken }).IsUnique().HasFilter("ended_at is null").HasDatabaseName("uq_team_stand_ins_live");
            standIn.HasIndex(s => s.TeamId).HasDatabaseName("idx_team_stand_ins_team");
            standIn.HasIndex(s => s.Token).HasDatabaseName("idx_team_stand_ins_token");
            standIn.HasIndex(s => s.CoordinatorToken).HasDatabaseName("idx_team_stand_ins_coordinator");
            standIn.ToTable(t => t.HasCheckConstraint("ck_team_stand_ins_other", "token <> coordinator_token"));
        });

        ConfigureTeamGroups(modelBuilder);
    }

    // A group's rows of teams end as memberships do. Its people are not stored, but for the lead.
    private static void ConfigureTeamGroups(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TeamGroup>(group =>
        {
            group.Property(g => g.Name).HasMaxLength(100);
            group.Property(g => g.CreatedAt).HasDefaultValueSql("now()");
            group.HasIndex(g => g.LeadToken).HasDatabaseName("idx_team_groups_lead");
            group.ToTable(t =>
            {
                t.HasCheckConstraint("ck_team_groups_gender", "gender in (1, 2)");
                t.HasCheckConstraint("ck_team_groups_name_filled", "name <> ''");
            });
        });

        modelBuilder.Entity<TeamGroupTeam>(team =>
        {
            team.Property(t => t.AddedAt).HasDefaultValueSql("now()");
            team.HasOne<TeamGroup>().WithMany().HasForeignKey(t => t.GroupId).OnDelete(DeleteBehavior.Restrict);
            team.HasOne<Team>().WithMany().HasForeignKey(t => t.TeamId).OnDelete(DeleteBehavior.Restrict);
            team.HasIndex(t => new { t.GroupId, t.TeamId }).IsUnique().HasFilter("ended_at is null").HasDatabaseName("uq_team_group_teams_live");
            team.HasIndex(t => t.GroupId).HasDatabaseName("idx_team_group_teams_group");
            team.HasIndex(t => t.TeamId).HasDatabaseName("idx_team_group_teams_team");
        });

        modelBuilder.Entity<TeamGroupChange>(change =>
        {
            change.Property(c => c.Change).HasMaxLength(20);
            change.Property(c => c.OldValue).HasMaxLength(100);
            change.Property(c => c.NewValue).HasMaxLength(100);
            change.Property(c => c.ChangedAt).HasDefaultValueSql("now()");
            change.HasOne<TeamGroup>().WithMany().HasForeignKey(c => c.GroupId).OnDelete(DeleteBehavior.Restrict);
            change.HasOne<Team>().WithMany().HasForeignKey(c => c.TeamId).OnDelete(DeleteBehavior.Restrict);
            change.HasIndex(c => c.GroupId).HasDatabaseName("idx_team_group_changes_group");
            change.HasIndex(c => c.Token).HasDatabaseName("idx_team_group_changes_token");
            change.ToTable(t => t.HasCheckConstraint(
                "ck_team_group_changes_change",
                "change in ('created', 'renamed', 'team_added', 'team_removed', 'lead_set', 'lead_removed', 'closed')"));
        });
    }
}

internal sealed class Team
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public int Gender { get; set; }

    public int CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public int? ClosedBy { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }
}

internal sealed class TeamMember
{
    public int Id { get; set; }

    public int TeamId { get; set; }

    public int Token { get; set; }

    public string Position { get; set; } = string.Empty;

    public int AddedBy { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    public int? EndedBy { get; set; }

    public DateTimeOffset? EndedAt { get; set; }
}

internal sealed class TeamChange
{
    public int Id { get; set; }

    public int TeamId { get; set; }

    public int? Token { get; set; }

    public int? ForToken { get; set; }

    public string Change { get; set; } = string.Empty;

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public int ChangedBy { get; set; }

    public DateTimeOffset ChangedAt { get; set; }
}

internal sealed class TeamStandIn
{
    public int Id { get; set; }

    public int TeamId { get; set; }

    public int CoordinatorToken { get; set; }

    public int Token { get; set; }

    public int AddedBy { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    public int? EndedBy { get; set; }

    public DateTimeOffset? EndedAt { get; set; }
}

internal sealed class TeamGroup
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public int Gender { get; set; }

    public int? LeadToken { get; set; }

    public int CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public int? ClosedBy { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }
}

internal sealed class TeamGroupTeam
{
    public int Id { get; set; }

    public int GroupId { get; set; }

    public int TeamId { get; set; }

    public int AddedBy { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    public int? EndedBy { get; set; }

    public DateTimeOffset? EndedAt { get; set; }
}

internal sealed class TeamGroupChange
{
    public int Id { get; set; }

    public int GroupId { get; set; }

    public int? TeamId { get; set; }

    public int? Token { get; set; }

    public string Change { get; set; } = string.Empty;

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public int ChangedBy { get; set; }

    public DateTimeOffset ChangedAt { get; set; }
}

internal sealed class Role
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
}

internal sealed class PermissionEntry
{
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }
}

internal sealed class RolePermission
{
    public int RoleId { get; set; }

    public string Permission { get; set; } = string.Empty;
}

internal sealed class UserPermission
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public string Permission { get; set; } = string.Empty;

    public int? GrantedBy { get; set; }

    public DateTimeOffset GrantedAt { get; set; }

    public string? Reason { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public int? RevokedBy { get; set; }

    public string? RevokeReason { get; set; }
}

internal sealed class UserRole
{
    public int UserId { get; set; }

    public int RoleId { get; set; }
}

internal sealed class ClassAccessRule
{
    public int Id { get; set; }

    public int Token { get; set; }

    public int? Gender { get; set; }

    public string Note { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public int? GrantedBy { get; set; }

    public string? Reason { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public int? RevokedBy { get; set; }

    public string? RevokeReason { get; set; }
}

internal sealed class ClassAccessRuleCondition
{
    public int Id { get; set; }

    public int RuleId { get; set; }

    public string Field { get; set; } = string.Empty;

    public bool Negate { get; set; }

    public string? Value { get; set; }

    public int? LevelId { get; set; }
}
