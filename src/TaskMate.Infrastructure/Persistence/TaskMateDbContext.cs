using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TaskMate.Infrastructure.Identity;
using TaskMate.Infrastructure.Tasks;
using TaskMate.Infrastructure.Notifications;
using TaskMate.Infrastructure.Reports;

namespace TaskMate.Infrastructure.Persistence;

public sealed class TaskMateDbContext(
    DbContextOptions<TaskMateDbContext> options)
    : IdentityDbContext<TaskMateUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<ApiSession> ApiSessions => Set<ApiSession>();
    public DbSet<EmailVerificationCode> EmailVerificationCodes => Set<EmailVerificationCode>();
    public DbSet<TaskPosting> Tasks => Set<TaskPosting>();
    public DbSet<TaskReviewDecision> TaskReviewDecisions => Set<TaskReviewDecision>();
    public DbSet<TaskMateApplication> TaskApplications => Set<TaskMateApplication>();
    public DbSet<TaskMateAgreement> Agreements => Set<TaskMateAgreement>();
    public DbSet<AgreementVersion> AgreementVersions => Set<AgreementVersion>();
    public DbSet<AgreementConfirmation> AgreementConfirmations => Set<AgreementConfirmation>();
    public DbSet<TaskCompletion> TaskCompletions => Set<TaskCompletion>();
    public DbSet<PaymentEvent> PaymentEvents => Set<PaymentEvent>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationMessage> ConversationMessages => Set<ConversationMessage>();
    public DbSet<ConversationRead> ConversationReads => Set<ConversationRead>();
    public DbSet<ConversationEvent> ConversationEvents => Set<ConversationEvent>();
    public DbSet<TaskMateNotification> Notifications => Set<TaskMateNotification>();
    public DbSet<TaskMateRating> Ratings => Set<TaskMateRating>();
    public DbSet<TaskMateRatingScore> RatingScores => Set<TaskMateRatingScore>();
    public DbSet<TaskMateReport> Reports => Set<TaskMateReport>();
    public DbSet<TaskMateReportStatement> ReportStatements => Set<TaskMateReportStatement>();
    public DbSet<TaskMateReportEvidence> ReportEvidence => Set<TaskMateReportEvidence>();
    public DbSet<TaskMateReportMessageSnapshot> ReportMessageSnapshots => Set<TaskMateReportMessageSnapshot>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<TaskMateUser>(entity =>
        {
            entity.Property(user => user.Name).HasMaxLength(160).IsRequired();
            entity.Property(user => user.FirstName).HasMaxLength(80);
            entity.Property(user => user.MiddleInitial).HasMaxLength(8);
            entity.Property(user => user.LastName).HasMaxLength(80);
            entity.Property(user => user.AccountType).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(user => user.VerificationStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(user => user.IdNumber).HasMaxLength(255);
            entity.Property(user => user.InstitutionalEmail).HasMaxLength(255);
            entity.Property(user => user.Affiliation).HasMaxLength(255);
            entity.Property(user => user.EmployeeId).HasMaxLength(255);
            entity.Property(user => user.DepartmentUnit).HasMaxLength(255);
            entity.Property(user => user.OrganizationName).HasMaxLength(255);
            entity.Property(user => user.Position).HasMaxLength(255);
            entity.Property(user => user.SupportingInfo).HasMaxLength(1000);
            entity.Property(user => user.IsAdministrator).HasDefaultValue(false);
            entity.Property<string>("_classScheduleJson").HasColumnName("ClassScheduleJson").HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");
            entity.Property(user => user.InstitutionalEmailVerifiedAt).HasColumnType("timestamp with time zone");
        });

        builder.Entity<ApiSession>(entity =>
        {
            entity.HasKey(session => session.Id);
            entity.HasIndex(session => session.TokenHash).IsUnique();
            entity.HasIndex(session => new { session.UserId, session.ExpiresAt });
            entity.Property(session => session.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasOne(session => session.User).WithMany().HasForeignKey(session => session.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<EmailVerificationCode>(entity =>
        {
            entity.HasKey(code => code.Id);
            entity.HasIndex(code => new { code.UserId, code.Purpose, code.CreatedAt });
            entity.Property(code => code.Purpose).HasMaxLength(48).IsRequired();
            entity.Property(code => code.Email).HasMaxLength(255).IsRequired();
            entity.Property(code => code.CodeHash).HasMaxLength(64).IsRequired();
            entity.HasOne(code => code.User).WithMany().HasForeignKey(code => code.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TaskPosting>(entity =>
        {
            entity.HasKey(task => task.Id);
            entity.HasIndex(task => new { task.Status, task.CreatedAt });
            entity.HasIndex(task => task.PosterId);
            entity.Property(task => task.Title).HasMaxLength(160).IsRequired();
            entity.Property(task => task.Category).HasMaxLength(64).IsRequired();
            entity.Property(task => task.WorkType).HasMaxLength(32).IsRequired();
            entity.Property(task => task.Description).HasMaxLength(5000).IsRequired();
            entity.Property(task => task.RequiredActivities).HasMaxLength(3000);
            entity.Property(task => task.Deliverables).HasMaxLength(3000);
            entity.Property(task => task.SkillRequirements).HasMaxLength(2000);
            entity.Property(task => task.Complexity).HasMaxLength(16).IsRequired();
            entity.Property(task => task.PayTiming).HasMaxLength(32);
            entity.Property(task => task.PayTimingNote).HasMaxLength(500);
            entity.Property(task => task.WorkMode).HasMaxLength(16).IsRequired();
            entity.Property(task => task.WorkplaceName).HasMaxLength(255);
            entity.Property(task => task.WorkplaceAddress).HasMaxLength(500);
            entity.Property(task => task.ScheduleDays).HasColumnType("text[]");
            entity.Property(task => task.ScheduleNote).HasMaxLength(1000);
            entity.Property(task => task.Status).HasMaxLength(32).IsRequired();
            entity.Property(task => task.SubmissionRevision).HasDefaultValue(1).IsConcurrencyToken();
            entity.Property(task => task.ReviewNote).HasMaxLength(TaskReviewDecision.MaxNoteLength);
            entity.Property(task => task.Budget).HasPrecision(12, 2);
            entity.Property(task => task.EstimatedDurationHours).HasPrecision(6, 1);
            entity.HasOne(task => task.Poster).WithMany().HasForeignKey(task => task.PosterId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TaskReviewDecision>(entity =>
        {
            entity.HasKey(review => review.Id);
            entity.HasIndex(review => new { review.TaskId, review.SubmissionRevision }).IsUnique();
            entity.Property(review => review.Decision).HasMaxLength(32).IsRequired();
            entity.Property(review => review.Note).HasMaxLength(TaskReviewDecision.MaxNoteLength);
            entity.HasOne<TaskPosting>().WithMany().HasForeignKey(review => review.TaskId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(review => review.Reviewer).WithMany().HasForeignKey(review => review.ReviewerId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TaskMateApplication>(entity =>
        {
            entity.HasKey(application => application.Id);
            entity.HasIndex(application => new { application.TaskId, application.ApplicantId }).IsUnique();
            entity.HasIndex(application => new { application.ApplicantId, application.AppliedAt });
            entity.Property(application => application.Message).HasMaxLength(1000).IsRequired();
            entity.Property(application => application.Status).HasMaxLength(24).IsRequired();
            entity.Property(application => application.ProposedAmount).HasPrecision(12, 2);
            entity.HasOne(application => application.Task).WithMany(task => task.Applications).HasForeignKey(application => application.TaskId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(application => application.Applicant).WithMany().HasForeignKey(application => application.ApplicantId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TaskMateAgreement>(entity =>
        {
            entity.HasKey(agreement => agreement.Id);
            entity.HasIndex(agreement => new { agreement.TaskId, agreement.CreatedAt });
            entity.HasIndex(agreement => agreement.ApplicationId).IsUnique();
            entity.Property(agreement => agreement.Status).HasMaxLength(24).IsRequired();
            entity.Property(agreement => agreement.CancellationReason).HasMaxLength(1000);
            entity.HasOne<TaskPosting>().WithMany().HasForeignKey(agreement => agreement.TaskId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateApplication>().WithOne(application => application.Agreement)
                .HasForeignKey<TaskMateAgreement>(agreement => agreement.ApplicationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(agreement => agreement.PosterId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(agreement => agreement.StudentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AgreementVersion>().WithMany().HasForeignKey(agreement => agreement.CurrentVersionId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<AgreementVersion>(entity =>
        {
            entity.HasKey(version => version.Id);
            entity.HasIndex(version => new { version.AgreementId, version.VersionNumber }).IsUnique();
            entity.Property(version => version.Deliverables).HasMaxLength(3000).IsRequired();
            entity.Property(version => version.Terms).HasMaxLength(3000).IsRequired();
            entity.Property(version => version.FinalAmount).HasPrecision(12, 2);
            entity.Property(version => version.WorkMode).HasMaxLength(16).IsRequired();
            entity.Property(version => version.WorkplaceName).HasMaxLength(255);
            entity.Property(version => version.WorkplaceAddress).HasMaxLength(500);
            entity.Property(version => version.PaymentArrangement).HasMaxLength(500).IsRequired();
            entity.Property(version => version.Comment).HasMaxLength(1000);
            entity.HasOne(version => version.Agreement).WithMany(agreement => agreement.Versions).HasForeignKey(version => version.AgreementId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AgreementConfirmation>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.AgreementVersionId, item.UserId }).IsUnique();
            entity.HasOne(item => item.AgreementVersion).WithMany().HasForeignKey(item => item.AgreementVersionId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TaskCompletion>(entity =>
        {
            entity.HasKey(completion => completion.Id);
            entity.Property(completion => completion.DeliveredNote).HasMaxLength(1000);
            entity.Property(completion => completion.CompletionNote).HasMaxLength(1000);
            entity.HasIndex(completion => completion.AgreementId).IsUnique();
            entity.HasOne(completion => completion.Agreement).WithOne(agreement => agreement.Completion)
                .HasForeignKey<TaskCompletion>(completion => completion.AgreementId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<PaymentEvent>(entity =>
        {
            entity.HasKey(payment => payment.Id);
            entity.HasIndex(payment => new { payment.AgreementId, payment.CreatedAt });
            entity.Property(payment => payment.Event).HasMaxLength(32).IsRequired();
            entity.Property(payment => payment.Method).HasMaxLength(32);
            entity.Property(payment => payment.Note).HasMaxLength(1000);
            entity.Property(payment => payment.Amount).HasPrecision(12, 2);
            entity.HasOne(payment => payment.Agreement).WithMany(agreement => agreement.PaymentEvents)
                .HasForeignKey(payment => payment.AgreementId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(payment => payment.ActorId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Conversation>(entity =>
        {
            entity.HasKey(conversation => conversation.Id);
            entity.HasIndex(conversation => conversation.ApplicationId).IsUnique();
            entity.HasOne(conversation => conversation.Application).WithOne(application => application.Conversation).HasForeignKey<Conversation>(conversation => conversation.ApplicationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskPosting>().WithMany().HasForeignKey(conversation => conversation.TaskId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(conversation => conversation.PosterId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(conversation => conversation.ApplicantId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ConversationMessage>(entity =>
        {
            entity.HasKey(message => message.Id);
            entity.HasIndex(message => new { message.ConversationId, message.CreatedAt });
            entity.Property(message => message.Body).HasMaxLength(1000).IsRequired();
            entity.HasOne(message => message.Conversation).WithMany(conversation => conversation.Messages).HasForeignKey(message => message.ConversationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(message => message.SenderId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ConversationRead>(entity =>
        {
            entity.HasKey(read => new { read.ConversationId, read.UserId });
            entity.HasOne<Conversation>().WithMany().HasForeignKey(read => read.ConversationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(read => read.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ConversationEvent>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Event).HasMaxLength(32).IsRequired();
            entity.HasIndex(item => new { item.ConversationId, item.CreatedAt });
            entity.HasOne<Conversation>().WithMany().HasForeignKey(item => item.ConversationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TaskMateNotification>(entity =>
        {
            entity.HasKey(notification => notification.Id);
            entity.HasIndex(notification => new { notification.UserId, notification.CreatedAt });
            entity.HasIndex(notification => new { notification.UserId, notification.ReadAt, notification.CreatedAt });
            entity.Property(notification => notification.Event).HasMaxLength(48).IsRequired();
            entity.Property(notification => notification.Title).HasMaxLength(120).IsRequired();
            entity.Property(notification => notification.Body).HasMaxLength(240).IsRequired();
            entity.Property(notification => notification.LocalTarget).HasMaxLength(500).IsRequired();
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(notification => notification.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TaskMateRating>(entity =>
        {
            entity.HasKey(rating => rating.Id);
            entity.HasIndex(rating => new { rating.AgreementId, rating.RaterId }).IsUnique();
            entity.HasIndex(rating => new { rating.RateeId, rating.IsHidden });
            entity.Property(rating => rating.Direction).HasMaxLength(32).IsRequired();
            entity.Property(rating => rating.OverallExperience).IsRequired();
            entity.Property(rating => rating.Comment).HasMaxLength(1000);
            entity.Property(rating => rating.HiddenReason).HasMaxLength(1000);
            entity.HasOne<TaskMateAgreement>().WithMany(agreement => agreement.Ratings)
                .HasForeignKey(rating => rating.AgreementId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskPosting>().WithMany().HasForeignKey(rating => rating.TaskId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(rating => rating.RaterId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(rating => rating.RateeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(rating => rating.HiddenBy).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<TaskMateRatingScore>(entity =>
        {
            entity.HasKey(score => score.Id);
            entity.HasIndex(score => new { score.RatingId, score.Dimension }).IsUnique();
            entity.Property(score => score.Dimension).HasMaxLength(64).IsRequired();
            entity.HasOne<TaskMateRating>().WithMany(rating => rating.Scores)
                .HasForeignKey(score => score.RatingId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TaskMateReport>(entity =>
        {
            entity.HasKey(report => report.Id);
            entity.HasIndex(report => new { report.ReporterId, report.ReportedUserId, report.TaskId, report.Type, report.Status });
            entity.HasIndex(report => new { report.Status, report.Priority, report.CreatedAt });
            entity.Property(report => report.Type).HasMaxLength(64).IsRequired();
            entity.Property(report => report.Priority).HasMaxLength(24).IsRequired();
            entity.Property(report => report.Description).HasMaxLength(3000).IsRequired();
            entity.Property(report => report.Status).HasMaxLength(24).IsRequired();
            entity.Property(report => report.Outcome).HasMaxLength(48);
            entity.Property(report => report.AdminNote).HasMaxLength(3000);
            entity.Property(report => report.EscalationNote).HasMaxLength(3000);
            entity.Property(report => report.ResolutionMessage).HasMaxLength(3000);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(report => report.ReporterId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(report => report.ReportedUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskPosting>().WithMany().HasForeignKey(report => report.TaskId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateAgreement>().WithMany().HasForeignKey(report => report.AgreementId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ConversationMessage>().WithMany().HasForeignKey(report => report.ReportedMessageId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(report => report.ReviewedBy).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(report => report.EscalatedBy).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<TaskMateReportStatement>(entity =>
        {
            entity.HasKey(statement => statement.Id);
            entity.HasIndex(statement => new { statement.ReportId, statement.CreatedAt });
            entity.Property(statement => statement.Role).HasMaxLength(24).IsRequired();
            entity.Property(statement => statement.Body).HasMaxLength(3000).IsRequired();
            entity.HasOne<TaskMateReport>().WithMany().HasForeignKey(statement => statement.ReportId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(statement => statement.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TaskMateReportEvidence>(entity =>
        {
            entity.HasKey(evidence => evidence.Id);
            entity.HasIndex(evidence => evidence.StoredPath).IsUnique();
            entity.Property(evidence => evidence.OriginalName).HasMaxLength(255).IsRequired();
            entity.Property(evidence => evidence.StoredPath).HasMaxLength(500).IsRequired();
            entity.Property(evidence => evidence.Mime).HasMaxLength(128).IsRequired();
            entity.HasOne<TaskMateReport>().WithMany().HasForeignKey(evidence => evidence.ReportId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(evidence => evidence.UploadedBy).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TaskMateReportMessageSnapshot>(entity =>
        {
            entity.HasKey(snapshot => snapshot.Id);
            entity.HasIndex(snapshot => new { snapshot.ReportId, snapshot.MessageId }).IsUnique();
            entity.Property(snapshot => snapshot.SenderDisplayName).HasMaxLength(255).IsRequired();
            entity.Property(snapshot => snapshot.Body).HasMaxLength(1000).IsRequired();
            entity.HasOne<TaskMateReport>().WithMany().HasForeignKey(snapshot => snapshot.ReportId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ConversationMessage>().WithMany().HasForeignKey(snapshot => snapshot.MessageId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaskMateUser>().WithMany().HasForeignKey(snapshot => snapshot.SenderId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}


