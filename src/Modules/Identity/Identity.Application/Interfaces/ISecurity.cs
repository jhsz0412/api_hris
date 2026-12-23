using Identity.Application.DTOs;
using Identity.Domain.Entities;

namespace Identity.Application.Interfaces;

public interface IPasswordService
{
    string Hash(string password);
    bool Verify(string hash, string password);
    void VerifyDummy(string password);
}

public interface ITokenService
{
    LoginResponse Issue(User user, EmployeeAccess? employee);
}
