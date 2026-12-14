using System.Linq;
using Moq;
using VirtoCommerce.MCP.Core.Roles;
using VirtoCommerce.Platform.Core.Security;
using Xunit;

namespace VirtoCommerce.MCP.Tests.Roles;

[Trait("Category", "Unit")]
public class McpRoleAssemblerTests
{
    private const string RoleId = "store-administrator";
    private const string StoreModule = "VirtoCommerce.Store";
    private const string CatalogModule = "VirtoCommerce.Catalog";
    private const string InventoryModule = "VirtoCommerce.Inventory";

    [Fact]
    public void GetRole_Should_ListTheRolesOwnPermissionsFirst_ThenTheAdditions_ThenTheSources()
    {
        // Arrange
        var assembler = new McpRoleAssembler(
            [Role(RoleId, StoreModule, "store:access", "store:read")],
            [Addition(RoleId, InventoryModule, "inventory:fulfillment:read")],
            [Source(Addition(RoleId, CatalogModule, "catalog:read"))]);

        // Act
        var role = assembler.GetRole(RoleId);

        // Assert
        Assert.Equal(
            [("store:access", StoreModule), ("store:read", StoreModule), ("inventory:fulfillment:read", InventoryModule), ("catalog:read", CatalogModule)],
            role.Permissions.Select(x => (x.Name, x.ModuleId)));
    }

    [Fact]
    public void GetRoles_Should_DropAnAddition_ToARoleNoModuleDeclares()
    {
        // Arrange
        var assembler = new McpRoleAssembler(
            [Role(RoleId, StoreModule, "store:read")],
            [Addition("catalog-manager", InventoryModule, "inventory:read")],
            [Source(Addition("content-author", CatalogModule, "catalog:read"))]);

        // Act
        var roles = assembler.GetRoles();

        // Assert
        var role = Assert.Single(roles);
        Assert.Equal(["store:read"], role.GetPermissionNames());
    }

    [Fact]
    public void GetRole_Should_KeepAPermission_OncePerModuleThatAddsIt()
    {
        // Arrange
        var assembler = new McpRoleAssembler(
            [Role(RoleId, StoreModule, "store:read")],
            [
                Addition(RoleId, CatalogModule, new McpRolePermission { Name = "store:read", Reason = "Catalog's tools read the store's catalog." }),
                Addition(RoleId, CatalogModule, new McpRolePermission { Name = "STORE:READ", Reason = "Said twice." }),
            ],
            []);

        // Act
        var role = assembler.GetRole(RoleId);

        // Assert
        Assert.Equal([StoreModule, CatalogModule], role.Permissions.Select(x => x.ModuleId));
        Assert.Equal("Catalog's tools read the store's catalog.", role.Permissions[1].Reason);
        Assert.Equal(["store:read"], role.GetPermissionNames());
    }

    [Fact]
    public void GetRoles_Should_KeepTheLastDeclaration_When_AnIdIsDeclaredTwice()
    {
        // Arrange
        var original = Role(RoleId, StoreModule, "store:read");
        var replacement = Role("Store-Administrator", "Contoso.Store", "store:read", "contoso:read");
        replacement.Name = "Contoso store administrator";
        var assembler = new McpRoleAssembler([original, replacement], [Addition(RoleId, CatalogModule, "catalog:read")], []);

        // Act
        var roles = assembler.GetRoles();

        // Assert
        var role = Assert.Single(roles);
        Assert.Same(replacement, role.Role);
        Assert.Equal(["store:read", "contoso:read", "catalog:read"], role.GetPermissionNames());
        Assert.Same(role.Role, assembler.GetRole(RoleId).Role);
    }

    [Fact]
    public void GetRole_Should_TakeTheModuleOfThePermission_BeforeTheModuleOfItsRoleOrAddition()
    {
        // Arrange
        var role = Role(RoleId, StoreModule);
        role.Permissions.Add(new McpRolePermission { Name = "platform:setting:read", ModuleId = "VirtoCommerce.MCP" });
        var assembler = new McpRoleAssembler(
            [role],
            [Addition(RoleId, CatalogModule, new McpRolePermission { Name = "pricing:read", ModuleId = "VirtoCommerce.Pricing" })],
            []);

        // Act
        var permissions = assembler.GetRole(RoleId).Permissions;

        // Assert
        Assert.Equal(["VirtoCommerce.MCP", "VirtoCommerce.Pricing"], permissions.Select(x => x.ModuleId));
    }

    // A part of a setup names no module: the permission belongs to the module that registered it, and to nobody when
    // it is the platform's own.
    [Fact]
    public void GetRole_Should_TakeTheModuleThatRegisteredThePermission_When_TheAdditionNamesNone()
    {
        // Arrange
        var registrar = new Mock<IPermissionsRegistrar>();
        registrar.Setup(x => x.GetAllPermissions()).Returns(
        [
            new Permission { Name = "store:read", ModuleId = StoreModule },
            new Permission { Name = "catalog:read", ModuleId = CatalogModule },
            new Permission { Name = "platform:asset:read" },
        ]);
        var assembler = new McpRoleAssembler(
            [Role(RoleId, StoreModule, "store:read")],
            [],
            [Source(Addition(RoleId, moduleId: null, "store:read", "catalog:read", "platform:asset:read", "unknown:read"))],
            registrar.Object);

        // Act
        var role = assembler.GetRole(RoleId);

        // Assert
        Assert.Equal(
            [("store:read", StoreModule), ("catalog:read", CatalogModule), ("platform:asset:read", null), ("unknown:read", null)],
            role.Permissions.Select(x => (x.Name, x.ModuleId)));
    }

    [Fact]
    public void GetRole_Should_LeaveTheModuleEmpty_When_NothingNamesIt_AndThereIsNoRegistrar()
    {
        // Arrange
        var assembler = new McpRoleAssembler([Role(RoleId, StoreModule)], [], [Source(Addition(RoleId, moduleId: null, "catalog:read"))]);

        // Act
        var permission = Assert.Single(assembler.GetRole(RoleId).Permissions);

        // Assert
        Assert.Null(permission.ModuleId);
    }

    [Fact]
    public void GetRole_Should_NotChangeTheRegisteredDeclarations()
    {
        // Arrange
        var role = Role(RoleId, StoreModule, "store:read");
        var addition = Addition(RoleId, moduleId: null, "catalog:read");
        var registrar = new Mock<IPermissionsRegistrar>();
        registrar.Setup(x => x.GetAllPermissions()).Returns([new Permission { Name = "catalog:read", ModuleId = CatalogModule }]);
        var assembler = new McpRoleAssembler([role], [addition], [], registrar.Object);

        // Act
        var assembled = assembler.GetRole(RoleId);

        // Assert
        Assert.Equal([StoreModule, CatalogModule], assembled.Permissions.Select(x => x.ModuleId));
        Assert.Null(role.Permissions.Single().ModuleId);
        Assert.Null(addition.Permissions.Single().ModuleId);
        Assert.DoesNotContain(assembled.Permissions, x => role.Permissions.Contains(x) || addition.Permissions.Contains(x));
    }

    [Fact]
    public void GetRole_Should_ReturnNull_When_NoModuleDeclaresTheRole()
    {
        // Arrange
        var assembler = new McpRoleAssembler([Role(RoleId, StoreModule, "store:read")], [Addition("catalog-manager", CatalogModule, "catalog:read")], []);

        // Act & Assert
        Assert.Null(assembler.GetRole("catalog-manager"));
    }

    [Fact]
    public void GetPermissionNames_Should_ListEachNameOnce_InTheOrderOfTheRole()
    {
        // Arrange
        var role = new McpAssembledRole
        {
            Permissions =
            [
                new McpRolePermission { Name = "store:read", ModuleId = StoreModule },
                new McpRolePermission { Name = "catalog:read", ModuleId = CatalogModule },
                new McpRolePermission { Name = "Store:Read", ModuleId = CatalogModule },
            ],
        };

        // Act & Assert
        Assert.Equal(["store:read", "catalog:read"], role.GetPermissionNames());
    }

    private static McpRole Role(string id, string moduleId, params string[] permissions)
    {
        return new McpRole
        {
            Id = id,
            ModuleId = moduleId,
            Name = id,
            Permissions = permissions.Select(x => new McpRolePermission { Name = x }).ToList(),
        };
    }

    private static McpRoleAddition Addition(string roleId, string moduleId, params string[] permissions)
    {
        return Addition(roleId, moduleId, permissions.Select(x => new McpRolePermission { Name = x }).ToArray());
    }

    private static McpRoleAddition Addition(string roleId, string moduleId, params McpRolePermission[] permissions)
    {
        return new McpRoleAddition { RoleId = roleId, ModuleId = moduleId, Permissions = permissions.ToList() };
    }

    private static IMcpRoleSource Source(params McpRoleAddition[] additions)
    {
        var source = new Mock<IMcpRoleSource>();
        source.Setup(x => x.GetAdditions()).Returns(additions);

        return source.Object;
    }
}
