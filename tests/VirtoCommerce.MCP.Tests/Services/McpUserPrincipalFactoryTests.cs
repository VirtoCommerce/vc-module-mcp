using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using ModelContextProtocol;
using Moq;
using VirtoCommerce.MCP.Core.Extensions;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.MCP.Web.Services;
using VirtoCommerce.Platform.Core.Security;
using Xunit;

namespace VirtoCommerce.MCP.Tests.Services;

// The principal of another user, as a sign-in gives it: none for a user who does not exist or is locked out. The
// requester of an approved change is that user's principal only when another user approved the change, and a requester
// who is gone refuses the run.
[Trait("Category", "Unit")]
public class McpUserPrincipalFactoryTests
{
    private const string UserId = "user-1";
    private const string LockedUserId = "locked-1";
    private const string ApproverId = "approver-1";

    private readonly Mock<UserManager<ApplicationUser>> _userManager =
        new(Mock.Of<IUserStore<ApplicationUser>>(), null, null, null, null, null, null, null, null);

    private readonly IMcpUserPrincipalFactory _factory;

    public McpUserPrincipalFactoryTests()
    {
        _userManager.Setup(x => x.FindByIdAsync(UserId)).ReturnsAsync(new ApplicationUser { Id = UserId });
        _userManager.Setup(x => x.FindByIdAsync(LockedUserId)).ReturnsAsync(new ApplicationUser { Id = LockedUserId });
        _userManager.Setup(x => x.IsLockedOutAsync(It.Is<ApplicationUser>(user => user.Id == LockedUserId))).ReturnsAsync(true);

        var claimsPrincipalFactory = new Mock<IUserClaimsPrincipalFactory<ApplicationUser>>();
        claimsPrincipalFactory
            .Setup(x => x.CreateAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync((ApplicationUser user) => new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", user.Id)], "Identity.Application")));

        _factory = new McpUserPrincipalFactory(() => _userManager.Object, claimsPrincipalFactory.Object);
    }

    [Fact]
    public async Task CreateAsync_Should_GiveThePrincipalASignInGives()
    {
        // Act
        var principal = await _factory.CreateAsync(UserId);

        // Assert
        Assert.Equal(UserId, principal.FindFirst("sub")?.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("gone-1")]
    [InlineData(LockedUserId)]
    public async Task CreateAsync_Should_GiveNoPrincipal_When_TheUserDoesNotExistOrIsLockedOut(string userId)
    {
        // Act
        var principal = await _factory.CreateAsync(userId);

        // Assert
        Assert.Null(principal);
    }

    [Fact]
    public async Task CreateRequesterAsync_Should_GiveTheRequester_Of_AChangeAnotherUserApproved()
    {
        // Act
        var requester = await _factory.CreateRequesterAsync(UserId, ApproverId);

        // Assert
        Assert.Equal(UserId, requester.FindFirst("sub")?.Value);
    }

    // Without a requester, or when the approver requested the change, the approver's access alone decides.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(ApproverId)]
    [InlineData("APPROVER-1")]
    public async Task CreateRequesterAsync_Should_GiveNoRequester_When_TheApproverAloneDecides(string requesterId)
    {
        // Act
        var requester = await _factory.CreateRequesterAsync(requesterId, ApproverId);

        // Assert
        Assert.Null(requester);
        _userManager.Verify(x => x.FindByIdAsync(It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData("gone-1")]
    [InlineData(LockedUserId)]
    public async Task CreateRequesterAsync_Should_RefuseTheRun_When_TheRequesterIsGoneOrLockedOut(string requesterId)
    {
        // Act
        var exception = await Assert.ThrowsAsync<McpException>(() => _factory.CreateRequesterAsync(requesterId, ApproverId));

        // Assert
        Assert.Equal("The user who requested the change no longer exists or is locked out.", exception.Message);
    }
}
