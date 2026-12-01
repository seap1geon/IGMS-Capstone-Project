return args.Contains("--redirects")
    ? await LoginRedirectTests.RunAsync(Directory.GetCurrentDirectory())
    : await AuthAdminTests.RunAsync(Directory.GetCurrentDirectory());
