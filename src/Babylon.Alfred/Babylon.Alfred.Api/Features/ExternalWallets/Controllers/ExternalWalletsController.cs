using Babylon.Alfred.Api.Features.ExternalWallets.Models.Requests;
using Babylon.Alfred.Api.Features.ExternalWallets.Models.Responses;
using Babylon.Alfred.Api.Features.ExternalWallets.Services;
using Babylon.Alfred.Api.Shared.Controllers;
using Babylon.Alfred.Api.Shared.Extensions;
using Babylon.Alfred.Api.Shared.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Babylon.Alfred.Api.Features.ExternalWallets.Controllers;

[Authorize]
[Route("api/v1/external-wallets")]
public class ExternalWalletsController(IExternalWalletService externalWalletService) : BabylonControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ApiResponse<object>>> AddWallet([FromBody] AddWalletRequest request)
    {
        await externalWalletService.AddWalletAsync(User.GetUserId(), request.Address, request.Chain, request.Label);
        return Created<object>(new { });
    }

    [HttpGet("value")]
    public async Task<ActionResult<ApiResponse<List<WalletValueDto>>>> GetValue()
    {
        var values = await externalWalletService.GetWalletValuesAsync(User.GetUserId());
        return Success(values);
    }
}
