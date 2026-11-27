using Forum.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Moderation.API.Models;
using Moderation.Application;
using Moderation.Domain;

namespace Moderation.API.Controllers;

/// <summary>The rules API of spec/features/05-moderation.md §1. The use cases are in <see cref="RuleService"/>.</summary>
[Route("rules")]
public sealed class RulesController(RuleService rules) : ForumControllerBase
{
    /// <summary>Anyone can read the rules.</summary>
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await rules.ListAsync(cancellationToken));

    [HttpPost]
    [Authorize(Policy = ForumAuth.SupportPolicy)]
    public async Task<IActionResult> Add(RuleRequest request, CancellationToken cancellationToken) =>
        await rules.AddAsync(request.Code, request.Title, request.Description, request.Keywords, request.Active, cancellationToken) switch
        {
            AddRuleResult.Added added => Created($"/rules/{added.Rule.Code}", added.Rule),
            AddRuleResult.Invalid => InvalidRule(),
            _ => Conflict("rule-code-taken", "There is a rule with this code already."),
        };

    // The code in the path is the rule; one in the body is ignored.
    [HttpPut("{code}")]
    [Authorize(Policy = ForumAuth.SupportPolicy)]
    public async Task<IActionResult> Replace(string code, RuleRequest request, CancellationToken cancellationToken) =>
        await rules.ReplaceAsync(code, request.Title, request.Description, request.Keywords, request.Active, cancellationToken) switch
        {
            ReplaceRuleResult.Replaced replaced => Ok(replaced.Rule),
            ReplaceRuleResult.Invalid => InvalidRule(),
            _ => NotFound("rule-not-found", "No such rule."),
        };

    // 204 whether or not the rule was there: deleting twice ends in the same place.
    [HttpDelete("{code}")]
    [Authorize(Policy = ForumAuth.SupportPolicy)]
    public async Task<IActionResult> Delete(string code, CancellationToken cancellationToken)
    {
        await rules.DeleteAsync(code, cancellationToken);
        return NoContent();
    }

    private IActionResult InvalidRule() => BadRequest(
        "invalid-rule",
        $"A rule needs a code (1 to 64 letters, digits, '.', '_' or '-'), a title (1 to {Rule.MaxTitleLength} characters), "
        + $"a description (1 to {Rule.MaxDescriptionLength} characters) and at most {Rule.MaxKeywords} keywords of 1 to {Rule.MaxKeywordLength} characters.");
}
