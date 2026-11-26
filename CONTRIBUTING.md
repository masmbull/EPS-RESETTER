# Contributing to EPS-RESETTER

Thank you for your interest in contributing! This document outlines the guidelines for contributing to EPS-RESETTER.

## Code of Conduct

This project follows a code of conduct based on respect and constructive collaboration. By participating, you agree to uphold these principles.

## How to Contribute

### Reporting Issues
- Use the GitHub issue tracker
- Include reproducible steps, expected vs actual behavior
- Include OS version, .NET version, and printer model if relevant
- Do not include personal data or credentials

### Pull Requests
1. Fork the repository
2. Create a feature branch from `main`
3. Make your changes
4. Ensure all tests pass: `dotnet test EpsonResetter.sln`
5. Ensure build is clean: `dotnet build EpsonResetter.sln`
6. Submit a pull request with a clear description

### Development Setup

```powershell
# Clone
git clone https://github.com/masmbull/EPS-RESETTER.git
cd EPS-RESETTER

# Restore
dotnet restore EpsonResetter.sln

# Build
dotnet build EpsonResetter.sln -c Release

# Run tests
dotnet test EpsonResetter.sln

# Run app
dotnet run --project src/EpsonResetter.App -c Release
```

### Coding Standards
- C# 12, .NET 8
- Nullable reference types enabled
- No comments unless absolutely necessary
- Follow existing naming conventions
- Use `INotifyPropertyChanged` via CommunityToolkit.Mvvm
- Hardware-dependent code must be behind interfaces for testability

### Testing
- All new features should have corresponding tests
- Tests use xUnit with manual fakes (no Moq)
- Use `FakePrinterProvider`, `FakeProbe`, etc. from `TestFakes.cs`
- Tests must not touch physical printers

### Safety
- **Never implement reset executors, service utilities, or undocumented commands**
- All model compatibility data must be verified and documented
- No credentials are stored or requested
- TLS certificate validation is never disabled

## License

This project is licensed under the MIT License. See [LICENSE](LICENSE) for details.
