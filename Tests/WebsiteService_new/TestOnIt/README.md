# WebsiteService test application

This is a Windows Forms executable that hosts the WebsiteService example.

## Run

    dotnet run --project Tests/WebsiteService_new/TestOnIt/TestOnIt.csproj

The project targets net8.0-windows and embeds the HTML page and image under Files. Build/run it on Windows with the Windows Desktop .NET workload.

## Default behavior

Program.Main starts an HttpService listener on port 8080, registers Pages and Files routes for embedded resources, starts the service, opens the local address in the default browser, and enters the WinForms message loop.

The HTML page includes a button and file input. The button callback demonstrates reading browser values and invoking a server-side delegate through the JavaScript integration layer.

The listener currently uses http://*:8080/, which may expose the sample to other network interfaces. Restrict it to loopback for local testing and do not deploy without addressing the HttpService remote-action security warning.
