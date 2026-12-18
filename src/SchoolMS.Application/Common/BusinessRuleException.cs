namespace SchoolMS.Application.Common;

/// <summary>A rule was broken. The message is safe to show to the user.</summary>
public class BusinessRuleException(string message) : Exception(message);

public class NotFoundException(string what) : BusinessRuleException($"{what} was not found.");

public class ForbiddenException() : BusinessRuleException(Resources.Strings.Forbidden);
