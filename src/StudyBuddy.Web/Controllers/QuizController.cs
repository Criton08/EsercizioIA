using Microsoft.AspNetCore.Mvc;
using StudyBuddy.Web.Data;
using StudyBuddy.Web.Dtos;
using StudyBuddy.Web.Services;
using StudyBuddy.Web.Utils;

namespace StudyBuddy.Web.Controllers;

/// <summary>
/// RESTful controller exposing the quiz functionality.
/// Requires a logged-in user (fallback authorization policy) and only works on the user's own decks.
/// </summary>
[ApiController]
[Route("api/quiz")]
public class QuizController : ControllerBase
{
    private readonly IQuizService _quizService;
    private readonly IConfiguration _config;

    public QuizController(IQuizService quizService, IConfiguration config)
    {
        _quizService = quizService;
        _config = config;
    }

    /// <summary>
    /// GET api/quiz/{deckId} - returns the questions of a deck.
    /// </summary>
    [HttpGet("{deckId}")]
    public async Task<IActionResult> GetQuestions(int deckId)
    {
        if (!await _quizService.DeckIsVisibleToUserAsync(deckId, User.GetUserId()))
            return NotFound();

        var questions =await _quizService.GetQuestionsAsync(deckId);
        return Ok(questions);
    }

    /// <summary>
    /// GET api/quiz/{deckId}/questions - returns the questions of a deck with the correct answers.
    /// Only the deck owner can see them (they are shown on the deck page), so a quiz cannot be cheated.
    /// </summary>
    [HttpGet("{deckId}/questions")]
    public async Task<IActionResult> GetQuestionsWithAnswers(int deckId)
    {
        if (!await _quizService.DeckBelongsToUserAsync(deckId, User.GetUserId()))
            return NotFound();

        return Ok(await _quizService.GetQuestionsWithAnswersAsync(deckId));
    }

    /// <summary>
    /// POST api/quiz/submit - evaluates the answers and stores the result.
    /// </summary>
    [HttpPost("submit")]
    public async Task<IActionResult> Submit([FromBody] QuizSubmission submission)
    {
        // The user comes from the auth cookie: submission.UserId is ignored.
        var userId = User.GetUserId();
        if (submission?.Answers == null || submission.Answers.Count == 0)
            return BadRequest("answers are required"); // an empty quiz would be saved as a 0/0 result
        if (!await _quizService.DeckIsVisibleToUserAsync(submission.DeckId, userId))
            return NotFound();

        var outcome = await _quizService.EvaluateAsync(submission);

        // Persist the result for the statistics page.
        var helper = new DbHelper(_config.GetConnectionString("Default")!);
        helper.SaveResult(userId, submission.DeckId, outcome.Percentage, outcome.Correct, outcome.Total);

        return Ok(outcome);
    }

    /// <summary>
    /// POST api/quiz/{deckId}/questions - adds a new question.
    /// </summary>
    [HttpPost("{deckId}/questions")]
    public async Task<IActionResult> AddQuestion(int deckId, [FromBody] NewQuestionRequest request)
    {
        if (!await _quizService.DeckBelongsToUserAsync(deckId, User.GetUserId()))
            return NotFound();

        // Options are stored joined by '|', so they must be non-empty and cannot contain it.
        if (string.IsNullOrWhiteSpace(request.Domanda)
            || request.Opzioni == null
            || request.Opzioni.Count < 2
            || request.Opzioni.Any(o => string.IsNullOrWhiteSpace(o) || o.Contains('|'))
            || request.RispostaCorretta < 0
            || request.RispostaCorretta >= request.Opzioni.Count)
        {
            return BadRequest("a question needs text, at least 2 non-empty options without '|', and a valid correct index");
        }

        // Length limits, so a client cannot store huge texts.
        if (request.Domanda.Length > InputLimits.QuestionText
            || request.Opzioni.Count > InputLimits.QuestionOptionsMax
            || request.Opzioni.Any(o => o.Length > InputLimits.QuestionOption)
            || (request.Spiegazione?.Length ?? 0) > InputLimits.QuestionExplanation)
        {
            return BadRequest($"domanda max {InputLimits.QuestionText} characters, at most {InputLimits.QuestionOptionsMax} options of max {InputLimits.QuestionOption}, spiegazione max {InputLimits.QuestionExplanation}");
        }

        var question = await _quizService.AddQuestionAsync(deckId, request);
        return Ok(question);
    }

    /// <summary>
    /// DELETE api/quiz/questions/{questionId} - deletes a question of one of the user's own decks.
    /// </summary>
    [HttpDelete("questions/{questionId}")]
    public async Task<IActionResult> DeleteQuestion(int questionId)
    {
        return await _quizService.DeleteQuestionAsync(questionId, User.GetUserId()) ? Ok() : NotFound();
    }
}
