namespace TaskMate.Domain.Access;

public sealed record TaskMateAccessRules(
    bool StudentsCanPost,
    bool UnverifiedStudentsCanBrowse);
