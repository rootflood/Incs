# WebsiteService Windows Forms host test

This project demonstrates the library HttpService integrated into a Windows Forms application. The executable starts an HTTP listener, opens the local website in the default browser, and serves an embedded HTML page and image.

## Run

Open Tests/WebsiteService_new/HttpService.sln in Visual Studio on Windows, or run the Windows-targeted project from a compatible .NET 8 Windows environment:

    dotnet run --project Tests/WebsiteService_new/TestOnIt/TestOnIt.csproj

The project targets net8.0-windows and uses WinForms. It is not a cross-platform console sample.

## What it demonstrates

- Starts an HttpService listener at http://*:8080/.
- Serves Files/HTMLPage.html and Files/Monsajem_incs.jpg as embedded resources.
- Uses the JavaScript wrapper to read a textbox and file input in the browser.
- Calls js.RunAtServer to run a server-side action.
- Opens http://127.0.0.1:8080/ in the default browser.

## Security caution

The sample binds to all network interfaces with http://*:8080/ and the library HttpService includes remote delegate execution routes. Keep this sample on a trusted isolated network or change the binding to loopback and add an authentication/authorization layer before exposing it.
