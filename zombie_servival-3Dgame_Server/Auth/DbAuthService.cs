using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using zombie_survival_3Dgame_Server.Auth.Models;
using zombie_survival_3Dgame_Server.Common;
using zombie_survival_3Dgame_Server.Contracts.Auth;
using zombie_survival_3Dgame_Server.Data;
using zombie_survival_3Dgame_Server.Options;

namespace zombie_survival_3Dgame_Server.Auth;

public sealed class DbAuthService(
    GameDbContext dbContext,
    IEmailSender emailSender,
    IOptions<EmailAuthOptions> emailAuthOptions,
    ILogger<DbAuthService> logger) : IAuthService
{
    private readonly PasswordHasher<AppUser> _passwordHasher = new();
    private readonly PasswordHasher<AuthVerificationCode> _codeHasher = new();
    private readonly EmailAuthOptions _emailAuthOptions = emailAuthOptions.Value;

    public async Task<bool> IsUserNameAvailableAsync(string userName, CancellationToken cancellationToken)
    {
        return !await dbContext.Users.AsNoTracking()
            .AnyAsync(x => x.UserName == userName, cancellationToken);
    }

    public async Task<RegisterEmailCodeResult> SendRegisterEmailCodeAsync(
        SendRegisterEmailCodeRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        var exists = await dbContext.Users.AnyAsync(x => x.Email == normalizedEmail, cancellationToken);
        if (exists)
        {
            return new RegisterEmailCodeResult { Status = RegisterEmailCodeStatus.EmailAlreadyExists };
        }

        var now = DateTime.UtcNow;
        var code = GenerateNumericCode(_emailAuthOptions.CodeLength);
        var verificationCode = new AuthVerificationCode
        {
            Email = normalizedEmail,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(_emailAuthOptions.ExpirationMinutes)
        };
        verificationCode.CodeHash = _codeHasher.HashPassword(verificationCode, code);

        dbContext.AuthVerificationCodes.Add(verificationCode);
        await dbContext.SaveChangesAsync(cancellationToken);

        try
        {
            await emailSender.SendRegisterVerificationCodeAsync(normalizedEmail, code, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send registration verification email to {Email}", normalizedEmail);
            dbContext.AuthVerificationCodes.Remove(verificationCode);
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (Exception cleanupException)
            {
                logger.LogWarning(
                    cleanupException,
                    "Failed to remove an undelivered registration verification for {Email}.",
                    normalizedEmail);
            }

            return new RegisterEmailCodeResult { Status = RegisterEmailCodeStatus.EmailDeliveryFailed };
        }

        return new RegisterEmailCodeResult
        {
            Status = RegisterEmailCodeStatus.Sent,
            EmailVerificationId = verificationCode.Id,
            ExpiresAtUtc = verificationCode.ExpiresAtUtc
        };
    }

    public async Task<RegisterEmailVerificationResult> VerifyRegisterEmailCodeAsync(
        VerifyRegisterEmailCodeRequest request,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var verificationId = (request.EmailVerificationId ?? string.Empty).Trim();
        var verificationCode = await dbContext.AuthVerificationCodes
            .SingleOrDefaultAsync(x => x.Id == verificationId, cancellationToken);

        if (verificationCode is null || verificationCode.ConsumedAtUtc is not null)
        {
            return new RegisterEmailVerificationResult { Status = RegisterEmailVerificationStatus.InvalidCode };
        }

        if (verificationCode.AttemptCount >= _emailAuthOptions.MaxAttempts)
        {
            return new RegisterEmailVerificationResult { Status = RegisterEmailVerificationStatus.TooManyAttempts };
        }

        if (verificationCode.ExpiresAtUtc <= now)
        {
            return new RegisterEmailVerificationResult { Status = RegisterEmailVerificationStatus.Expired };
        }

        var codeResult = _codeHasher.VerifyHashedPassword(
            verificationCode,
            verificationCode.CodeHash,
            (request.Code ?? string.Empty).Trim());

        if (codeResult is PasswordVerificationResult.Failed)
        {
            var updatedRows = await dbContext.AuthVerificationCodes
                .Where(x => x.Id == verificationId
                            && x.ConsumedAtUtc == null
                            && x.VerifiedAtUtc == null
                            && x.ExpiresAtUtc > now
                            && x.AttemptCount < _emailAuthOptions.MaxAttempts)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1)
                        .SetProperty(x => x.Version, x => x.Version + 1),
                    cancellationToken);

            if (updatedRows == 0)
            {
                return new RegisterEmailVerificationResult
                {
                    Status = RegisterEmailVerificationStatus.TooManyAttempts
                };
            }

            var attemptCount = verificationCode.AttemptCount + 1;
            return attemptCount >= _emailAuthOptions.MaxAttempts
                ? new RegisterEmailVerificationResult { Status = RegisterEmailVerificationStatus.TooManyAttempts }
                : new RegisterEmailVerificationResult { Status = RegisterEmailVerificationStatus.InvalidCode };
        }

        var verifiedRows = await dbContext.AuthVerificationCodes
            .Where(x => x.Id == verificationId
                        && x.ConsumedAtUtc == null
                        && x.VerifiedAtUtc == null
                        && x.ExpiresAtUtc > now
                        && x.AttemptCount < _emailAuthOptions.MaxAttempts)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.VerifiedAtUtc, now)
                    .SetProperty(x => x.Version, x => x.Version + 1),
                cancellationToken);

        if (verifiedRows == 0)
        {
            return new RegisterEmailVerificationResult
            {
                Status = RegisterEmailVerificationStatus.InvalidCode
            };
        }

        return new RegisterEmailVerificationResult
        {
            Status = RegisterEmailVerificationStatus.Success,
            EmailVerificationId = verificationCode.Id,
            VerifiedAtUtc = now
        };
    }

    //로그인 함수
    public async Task<AuthenticatedUser?> ValidateCredentialsAsync(
        string userName,
        string password,
        CancellationToken cancellationToken)
    {
        var normalizedUserName = userName.Trim();
        var user = await dbContext.Users
            .SingleOrDefaultAsync(x => x.UserName == normalizedUserName, cancellationToken);

        if (user is null)
        {
            return null;
        }

        //입력한 비밀번호를 해싱 했을때 값이 같은지 확인하는 기능
        var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (result is PasswordVerificationResult.Failed)
        {   
            return null;
        }

        return new AuthenticatedUser
        {
            Id = user.Id,
            UserName = user.UserName,
            Role = user.Role
        };
    }

    public async Task<RegisterResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var normalizedEmail = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        //이미 회원가입한 이메일인지 확인
        var exists = await dbContext.Users.AnyAsync(
            x => x.Email == normalizedEmail, cancellationToken);

        if (exists)
        {
            return new RegisterResult { Status = RegisterStatus.DuplicateEmail };
        }

        var now = DateTime.UtcNow;
        var verificationId = (request.EmailVerificationId ?? string.Empty).Trim();
        var verificationCode = await dbContext.AuthVerificationCodes
            .SingleOrDefaultAsync(x => x.Id == verificationId, cancellationToken);

        if (verificationCode is null || verificationCode.VerifiedAtUtc is null)
        {
            return new RegisterResult { Status = RegisterStatus.EmailVerificationInvalid };
        }

        if (verificationCode.ConsumedAtUtc is not null)
        {
            return new RegisterResult { Status = RegisterStatus.EmailVerificationAlreadyUsed };
        }

        if (verificationCode.ExpiresAtUtc <= now)
        {
            return new RegisterResult { Status = RegisterStatus.EmailVerificationExpired };
        }

        if (!string.Equals(verificationCode.Email, normalizedEmail, StringComparison.OrdinalIgnoreCase))
        {
            return new RegisterResult { Status = RegisterStatus.EmailMismatch };
        }

        //이름 중복인지 다시 한번더 확인
        if (!await IsUserNameAvailableAsync(request.UserName, cancellationToken))
        {
            return new RegisterResult { Status = RegisterStatus.DuplicateUserName };
        }

        var user = new AppUser
        {
            UserName = request.UserName,
            Email = normalizedEmail,
            Role = "Player",
            CreatedAtUtc = now
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);   
        verificationCode.ConsumedAtUtc = now;
        verificationCode.MarkChanged(); 

        dbContext.Users.Add(user);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await RestoreFailedRegistrationAsync(user, verificationCode, cancellationToken);
            if (dbContext.Entry(verificationCode).State != EntityState.Detached
                && verificationCode.ConsumedAtUtc is not null)
            {
                return new RegisterResult { Status = RegisterStatus.EmailVerificationAlreadyUsed };
            }

            throw;
        }
        catch (DbUpdateException exception) when (PersistenceErrors.IsDuplicateKey(exception))
        {
            await RestoreFailedRegistrationAsync(user, verificationCode, cancellationToken);
            if (await dbContext.Users.AsNoTracking().AnyAsync(x => x.Email == normalizedEmail, cancellationToken))
            {
                return new RegisterResult { Status = RegisterStatus.DuplicateEmail };
            }

            if (await dbContext.Users.AsNoTracking().AnyAsync(x => x.UserName == request.UserName, cancellationToken))
            {
                return new RegisterResult { Status = RegisterStatus.DuplicateUserName };
            }

            throw;
        }

        return new RegisterResult
        {
            Status = RegisterStatus.Created,
            User = new RegisterResponse
            {
                UserId = user.Id,
                UserName = user.UserName,
                Email = user.Email,
                Role = user.Role,
                CreatedAtUtc = user.CreatedAtUtc
            }
        };
    }

    private async Task RestoreFailedRegistrationAsync(
        AppUser user,
        AuthVerificationCode verificationCode,
        CancellationToken cancellationToken)
    {
        // SaveChanges rolls back the database transaction, but leaves tracked changes in memory.
        dbContext.Entry(user).State = EntityState.Detached;//변경사항 추적되지 않도록 변경
        await dbContext.Entry(verificationCode).ReloadAsync(cancellationToken);//verificationCode의 변경한 값을 db에 저장한 값으로 되될림 
    }

    private static string GenerateNumericCode(int length)
    {
        var codeLength = Math.Clamp(length, 4, 12);
        var digits = new char[codeLength];
        for (var i = 0; i < digits.Length; i++)
        {
            digits[i] = (char)('0' + RandomNumberGenerator.GetInt32(10));
        }

        return new string(digits);
    }
}
