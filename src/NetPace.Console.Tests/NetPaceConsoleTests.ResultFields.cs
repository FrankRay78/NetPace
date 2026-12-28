using System.Globalization;
using System.Text.Json;

namespace NetPace.Console.Tests;

/// <summary>
/// CSV and JSON carry the same fields under the same names: the server each result was measured
/// against, the machine that produced it, and whatever else the user asked to record. Each format
/// keeps its own shape for what is missing — CSV always has every built-in column and leaves a cell
/// empty, JSON leaves a built-in field out.
/// </summary>
public sealed partial class NetPaceConsoleTests
{
    public sealed class ResultFields
    {
        /// <summary>
        /// Every built-in CSV column, in the order the header names them: each measurement followed
        /// by what was measured about it, then the identity of the machine, then the server, then
        /// the device label, with any custom columns after those. The names and the order are an
        /// interface contract, because a script may read by name or by position, so a new column goes
        /// at the end of this list and one inserted, renamed or moved is a breaking change.
        /// </summary>
        private static readonly string[] BuiltInCsvColumns =
        [
            "Timestamp",
            "LatencyMilliseconds",
            "JitterMilliseconds",
            "DownloadSpeedBitsPerSecond",
            "DownloadSuccessCount",
            "DownloadFailureCount",
            "DownloadBytesProcessed",
            "DownloadLatencyMilliseconds",
            "DownloadLowestLatencyMilliseconds",
            "DownloadHighestLatencyMilliseconds",
            "DownloadJitterMilliseconds",
            "UploadSpeedBitsPerSecond",
            "UploadSuccessCount",
            "UploadFailureCount",
            "UploadBytesProcessed",
            "UploadLatencyMilliseconds",
            "UploadLowestLatencyMilliseconds",
            "UploadHighestLatencyMilliseconds",
            "UploadJitterMilliseconds",
            "LocalIPAddress",
            "Hostname",
            "ServerId",
            "ServerLocation",
            "ServerSponsor",
            "ServerUrl",
            "DeviceId"
        ];

        [Fact]
        public async Task Should_Report_The_Request_Counts_Under_Names_That_Say_They_Are_Counts()
        {
            // SCENARIO: Request counts carry their new names

            // Given the same speed test reported in both machine-readable formats.
            var csv = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv"], TestContext.Current.CancellationToken);
            var json = await GetCommandLineTestHost(StubServices()).RunAsync(["--json"], TestContext.Current.CancellationToken);

            // Then both carry each count under its new name, and neither holds an old one.
            Assert.Equal(0, csv.ExitCode);
            Assert.Equal(0, json.ExitCode);
            string[][] records = CsvOutput.Records(csv.Output);
            using var document = JsonDocument.Parse(json.Output);
            (string Name, int Value)[] counts =
            [
                ("DownloadSuccessCount", 150),
                ("DownloadFailureCount", 0),
                ("UploadSuccessCount", 32),
                ("UploadFailureCount", 0)
            ];
            foreach (var (name, value) in counts)
            {
                Assert.Equal(value.ToString(CultureInfo.InvariantCulture), CsvOutput.Field(records, name));
                Assert.Equal(value, document.RootElement.GetProperty(name).GetInt32());
            }

            string[] oldNames = ["DownloadSucceeded", "DownloadFailed", "UploadSucceeded", "UploadFailed"];
            foreach (string oldName in oldNames)
            {
                Assert.DoesNotContain(oldName, csv.Output, StringComparison.Ordinal);
                Assert.DoesNotContain(oldName, json.Output, StringComparison.Ordinal);
            }
        }

        [Fact]
        public async Task Should_Report_The_Same_Server_In_Csv_As_In_Json_For_The_Same_Run()
        {
            // SCENARIO: CSV reports the server each result used

            // Given the same speed test reported in both machine-readable formats.
            var csv = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv"], TestContext.Current.CancellationToken);
            var json = await GetCommandLineTestHost(StubServices()).RunAsync(["--json"], TestContext.Current.CancellationToken);

            // Then the CSV row names the server under the same column names JSON uses, carrying the
            // same values.
            Assert.Equal(0, csv.ExitCode);
            Assert.Equal(0, json.ExitCode);
            string[][] records = CsvOutput.Records(csv.Output);
            using var document = JsonDocument.Parse(json.Output);
            string[] serverFields = ["ServerLocation", "ServerSponsor", "ServerUrl"];
            foreach (string field in serverFields)
            {
                Assert.Equal(document.RootElement.GetProperty(field).GetString(), CsvOutput.Field(records, field));
            }
        }

        [Theory]
        [InlineData("192.168.1.20", "127.0.0.1", "192.168.1.20")]
        [InlineData("", "127.0.0.1", "::1")]
        public async Task Should_Report_The_Local_Address_Under_LocalIPAddress_And_Never_Loopback(
            string expected,
            params string[] addresses)
        {
            // SCENARIO: The local address is reported under a new name, never as loopback

            // Given a machine that lists a loopback address first.
            ServiceCollection Services()
            {
                var services = StubServices();
                services.AddSingleton<IClientInfoProvider>(
                    new ClientInfoProvider(() => addresses.Select(System.Net.IPAddress.Parse)));
                return services;
            }

            // When
            var csv = await GetCommandLineTestHost(Services()).RunAsync(["--csv"], TestContext.Current.CancellationToken);
            var json = await GetCommandLineTestHost(Services()).RunAsync(["--json"], TestContext.Current.CancellationToken);

            // Then both formats carry the address as LocalIPAddress, and neither has an IPAddress.
            Assert.Equal(0, csv.ExitCode);
            Assert.Equal(0, json.ExitCode);
            string[][] records = CsvOutput.Records(csv.Output);
            using var document = JsonDocument.Parse(json.Output);
            Assert.Equal(expected, CsvOutput.Field(records, "LocalIPAddress"));
            Assert.Equal(expected, document.RootElement.GetProperty("LocalIPAddress").GetString());
            Assert.DoesNotContain("IPAddress", records[0]);
            Assert.False(document.RootElement.TryGetProperty("IPAddress", out _));
        }

        [Fact]
        public async Task Should_Name_Every_Built_In_Csv_Column_In_The_Agreed_Order()
        {
            // Given a run in CSV.
            var result = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv"], TestContext.Current.CancellationToken);

            // Then the header names exactly the built-in columns, in the order each measurement's
            // figures sit beside it, with nothing else before the custom columns.
            Assert.Equal(0, result.ExitCode);
            string[][] records = CsvOutput.Records(result.Output);
            Assert.Equal(BuiltInCsvColumns, records[0]);
        }

        [Fact]
        public async Task Should_Report_The_Device_Label_In_Csv_And_In_Json()
        {
            // SCENARIO: Device label appears in CSV and JSON

            // Given a label for this machine.
            const string label = "kitchen-pi";

            // When one run writes CSV and another writes JSON.
            var csv = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv", "--device-id", label], TestContext.Current.CancellationToken);
            var json = await GetCommandLineTestHost(StubServices()).RunAsync(["--json", "--device-id", label], TestContext.Current.CancellationToken);

            // Then both carry the label as given.
            Assert.Equal(0, csv.ExitCode);
            Assert.Equal(0, json.ExitCode);
            Assert.Equal(label, CsvOutput.Field(CsvOutput.Records(csv.Output), "DeviceId"));
            using var document = JsonDocument.Parse(json.Output);
            Assert.Equal(label, document.RootElement.GetProperty("DeviceId").GetString());
        }

        [Fact]
        public async Task Should_Keep_The_Csv_Device_Column_When_No_Label_Is_Given()
        {
            // SCENARIO: CSV keeps the device column when no label is given

            // Given a CSV run with no device label.
            var result = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv"], TestContext.Current.CancellationToken);

            // Then the column is still there and its cell is empty, so a script reading by position
            // is not moved along by a label nobody gave.
            Assert.Equal(0, result.ExitCode);
            string[][] records = CsvOutput.Records(result.Output);
            Assert.Equal(records[0].Length, records[1].Length);
            Assert.Equal(string.Empty, CsvOutput.Field(records, "DeviceId"));
        }

        [Fact]
        public async Task Should_Omit_The_Json_Device_Field_When_No_Label_Is_Given()
        {
            // Given a JSON run with no device label.
            var result = await GetCommandLineTestHost(StubServices()).RunAsync(["--json"], TestContext.Current.CancellationToken);

            // Then the field is absent rather than empty, the shape JSON uses for what does not
            // apply.
            Assert.Equal(0, result.ExitCode);
            using var document = JsonDocument.Parse(result.Output);
            Assert.False(document.RootElement.TryGetProperty("DeviceId", out _));
        }

        [Fact]
        public async Task Should_Record_Custom_Fields_As_Trailing_Csv_Columns_In_Command_Line_Order()
        {
            // SCENARIO: Custom fields are recorded in CSV in command-line order

            // Given two custom fields.
            var result = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv", "--custom-field", "site=home", "--custom-field", "plan=500M"], TestContext.Current.CancellationToken);

            // Then the header ends with the built-in columns followed by the two keys in the order
            // they were given, and the row ends with their values.
            Assert.Equal(0, result.ExitCode);
            string[][] records = CsvOutput.Records(result.Output);
            Assert.Equal<string[]>(["site", "plan"], [.. records[0].TakeLast(2)]);
            Assert.Equal<string[]>(["home", "500M"], [.. records[1].TakeLast(2)]);

            // And the built-in columns before them are untouched.
            var builtIn = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv"], TestContext.Current.CancellationToken);
            string[][] builtInRecords = CsvOutput.Records(builtIn.Output);
            Assert.Equal(builtInRecords[0], records[0].Take(builtInRecords[0].Length));
            Assert.Equal(builtInRecords[1], records[1].Take(builtInRecords[1].Length));
        }

        [Fact]
        public async Task Should_Group_Custom_Fields_In_One_Json_Object()
        {
            // SCENARIO: Custom fields are grouped in JSON

            // Given two custom fields.
            var result = await GetCommandLineTestHost(StubServices()).RunAsync(["--json", "--custom-field", "site=home", "--custom-field", "plan=500M"], TestContext.Current.CancellationToken);

            // Then they are grouped in one object, holding both pairs as given.
            Assert.Equal(0, result.ExitCode);
            using var document = JsonDocument.Parse(result.Output);
            JsonElement customFields = document.RootElement.GetProperty("CustomFields");
            Assert.Equal("home", customFields.GetProperty("site").GetString());
            Assert.Equal("500M", customFields.GetProperty("plan").GetString());

            // And every built-in field reads exactly as it does without them.
            var builtIn = await GetCommandLineTestHost(StubServices()).RunAsync(["--json"], TestContext.Current.CancellationToken);
            using var builtInDocument = JsonDocument.Parse(builtIn.Output);
            foreach (JsonProperty property in builtInDocument.RootElement.EnumerateObject())
            {
                Assert.Equal(property.Value.GetRawText(), document.RootElement.GetProperty(property.Name).GetRawText());
            }
        }

        [Fact]
        public async Task Should_Omit_The_Json_Custom_Fields_Object_When_None_Are_Given()
        {
            // Given a JSON run with no custom fields.
            var result = await GetCommandLineTestHost(StubServices()).RunAsync(["--json"], TestContext.Current.CancellationToken);

            // Then the object is left out entirely rather than written empty.
            Assert.Equal(0, result.ExitCode);
            using var document = JsonDocument.Parse(result.Output);
            Assert.False(document.RootElement.TryGetProperty("CustomFields", out _));
        }

        [Fact]
        public async Task Should_Not_Let_A_Custom_Key_Replace_A_Built_In_Json_Field()
        {
            // SCENARIO: A custom key named like a built-in field does not replace it in JSON

            // Given a custom key named after a built-in field.
            var services = StubServices();
            services.AddSingleton<IClientInfoProvider>(new ClientInfoProviderStub { Hostname = "test-host" });
            var result = await GetCommandLineTestHost(services).RunAsync(["--json", "--custom-field", "Hostname=label"], TestContext.Current.CancellationToken);

            // Then the built-in field still holds the machine's hostname, and the custom pair sits
            // in its own object beside it.
            Assert.Equal(0, result.ExitCode);
            using var document = JsonDocument.Parse(result.Output);
            Assert.Equal("test-host", document.RootElement.GetProperty("Hostname").GetString());
            Assert.Equal("label", document.RootElement.GetProperty("CustomFields").GetProperty("Hostname").GetString());
        }

        [Fact]
        public async Task Should_Write_A_Second_Csv_Column_For_A_Custom_Key_Named_Like_A_Built_In()
        {
            // Given a custom key named after a built-in column. NetPace does not police the keys, so
            // CSV writes it as given — a second column of that name.
            var services = StubServices();
            services.AddSingleton<IClientInfoProvider>(new ClientInfoProviderStub { Hostname = "test-host" });
            var result = await GetCommandLineTestHost(services).RunAsync(["--csv", "--custom-field", "Hostname=label"], TestContext.Current.CancellationToken);

            // Then the built-in column still holds the machine's hostname and the custom column
            // follows it.
            Assert.Equal(0, result.ExitCode);
            string[][] records = CsvOutput.Records(result.Output);
            Assert.Equal(2, records[0].Count(column => column == "Hostname"));
            Assert.Equal("test-host", CsvOutput.Field(records, "Hostname"));
            Assert.Equal("Hostname", records[0][^1]);
            Assert.Equal("label", records[1][^1]);
        }

        [Theory]
        [InlineData("site")]
        [InlineData("=home")]
        [InlineData("")]
        public async Task Should_Reject_A_Custom_Field_That_Is_Not_A_Key_Value_Pair_Without_Measuring(string argument)
        {
            // SCENARIO: A custom field without a key and value is rejected

            // Given a speed tester that records the one call a run makes before measuring.
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When a custom field arrives with no key and value to read.
            var result = await host.RunAsync(["--csv", "--custom-field", argument], TestContext.Current.CancellationToken);

            // Then no test ran, the exit code reports the usage error, and the message names the
            // form expected so the user is not left with a bare failure.
            Assert.Empty(serviceCalls);
            Assert.NotEqual(0, result.ExitCode);
            Assert.Contains("key=value", result.ErrorOutput);
        }

        [Theory]
        [InlineData("--csv")]
        [InlineData("--json")]
        [InlineData("--simple")]
        [InlineData("--minimal")]
        [InlineData("")]
        public async Task Should_Reject_A_Malformed_Custom_Field_Whichever_Output_Mode_Is_Chosen(string modeSwitch)
        {
            // Given a run in each output mode. The empty row is the default output, selected by no
            // switch at all, which ignores custom fields altogether.
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When a malformed custom field is passed.
            string[] mode = modeSwitch.Length == 0 ? [] : [modeSwitch];
            var result = await host.RunAsync([.. mode, "--custom-field", "site"], TestContext.Current.CancellationToken);

            // Then it is refused before anything is measured, whichever format was asked for: a
            // mistyped field in a script fails loudly rather than being silently dropped.
            Assert.Empty(serviceCalls);
            Assert.NotEqual(0, result.ExitCode);
            Assert.Contains("key=value", result.ErrorOutput);
        }

        [Theory]
        [InlineData("expr=a=b", "expr", "a=b")]
        [InlineData("note=", "note", "")]
        [InlineData("plan=500M/mo, unlimited", "plan", "500M/mo, unlimited")]
        public async Task Should_Take_A_Custom_Field_Value_As_Everything_After_The_First_Equals(string argument, string key, string value)
        {
            // Given a custom field whose value itself contains an equals sign, is empty, or carries a
            // comma.
            var result = await GetCommandLineTestHost(StubServices()).RunAsync(["--json", "--custom-field", argument], TestContext.Current.CancellationToken);

            // Then the key is what precedes the first equals and the value is everything after it.
            Assert.Equal(0, result.ExitCode);
            using var document = JsonDocument.Parse(result.Output);
            Assert.Equal(value, document.RootElement.GetProperty("CustomFields").GetProperty(key).GetString());
        }

        [Fact]
        public async Task Should_Let_The_Last_Value_Win_For_A_Repeated_Custom_Key_In_Json()
        {
            // Given the same key given twice. A JSON object cannot hold it twice, so the last value
            // given wins.
            var result = await GetCommandLineTestHost(StubServices()).RunAsync(["--json", "--custom-field", "site=home", "--custom-field", "site=office"], TestContext.Current.CancellationToken);

            // Then one pair is written, carrying the last value.
            Assert.Equal(0, result.ExitCode);
            using var document = JsonDocument.Parse(result.Output);
            JsonElement customFields = document.RootElement.GetProperty("CustomFields");
            Assert.Single(customFields.EnumerateObject());
            Assert.Equal("office", customFields.GetProperty("site").GetString());
        }

        [Fact]
        public async Task Should_Write_Every_Repeated_Custom_Key_As_Its_Own_Csv_Column()
        {
            // Given the same key given twice. A CSV header can hold it twice, so both columns are
            // written as given.
            var result = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv", "--custom-field", "site=home", "--custom-field", "site=office"], TestContext.Current.CancellationToken);

            // Then both columns appear, each with the value given beside it.
            Assert.Equal(0, result.ExitCode);
            string[][] records = CsvOutput.Records(result.Output);
            Assert.Equal<string[]>(["site", "site"], [.. records[0].TakeLast(2)]);
            Assert.Equal<string[]>(["home", "office"], [.. records[1].TakeLast(2)]);
        }

        [Theory]
        [InlineData("")]
        [InlineData("--simple")]
        [InlineData("--minimal")]
        public async Task Should_Leave_The_Default_Minimal_And_Simple_Output_Untouched(string modeSwitch)
        {
            // Given the same speed test run twice, once plainly and once with a device label and a
            // custom field. Both describe the run for a log, not the measurement, so no output
            // written for a person to read shows them. The empty row is the default output, read at
            // a terminal: anywhere else default output writes the --simple lines, which would make
            // two rows of this theory the same writer.
            Func<IServiceCollection?, CommandLineTestHost> host =
                modeSwitch.Length == 0 ? GetInteractiveCommandLineTestHost : GetCommandLineTestHost;

            string[] mode = modeSwitch.Length == 0 ? [] : [modeSwitch];
            var plain = await host(StubServices()).RunAsync(mode, TestContext.Current.CancellationToken);
            var labelled = await host(StubServices()).RunAsync([.. mode, "--device-id", "kitchen-pi", "--custom-field", "site=home"], TestContext.Current.CancellationToken);

            // Then both runs are accepted and the two outputs are the same.
            Assert.Equal(0, plain.ExitCode);
            Assert.Equal(0, labelled.ExitCode);
            Assert.Equal(plain.Output, labelled.Output);
        }

        [Fact]
        public async Task Should_Carry_The_Same_Field_Names_In_Csv_As_In_Json()
        {
            // Given the same run reported in both machine-readable formats, with a device label and
            // a server that has an ID, so that neither format is leaving a built-in field out.
            var serverFile = Path.Combine(Path.GetTempPath(), $"netpace-servers-{Guid.NewGuid():N}.json");
            await System.IO.File.WriteAllTextAsync(serverFile, """[{ "url": "http://test1.com", "id": 1234 }]""", TestContext.Current.CancellationToken);
            string[] run = ["--device-id", "kitchen-pi", "--server-file", serverFile];

            TestResult csv, json;
            try
            {
                csv = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv", .. run], TestContext.Current.CancellationToken);
                json = await GetCommandLineTestHost(StubServices()).RunAsync(["--json", .. run], TestContext.Current.CancellationToken);
            }
            finally
            {
                System.IO.File.Delete(serverFile);
            }

            // Then the two carry exactly the same field names, so a field reaching only one of them
            // fails here rather than reaching a user.
            Assert.Equal(0, csv.ExitCode);
            Assert.Equal(0, json.ExitCode);
            using var document = JsonDocument.Parse(json.Output);
            string[] jsonFields = [.. document.RootElement.EnumerateObject().Select(property => property.Name).Order()];
            Assert.Equal<string[]>(jsonFields, [.. CsvOutput.Records(csv.Output)[0].Order()]);
        }

        [Theory]
        [InlineData("plan=500M/mo, unlimited", "plan", "500M/mo, unlimited")]
        [InlineData("note=he said \"ok\"", "note", "he said \"ok\"")]
        [InlineData("a,b=c", "a,b", "c")]
        public async Task Should_Recover_A_Custom_Field_From_Csv_Whatever_It_Carries(string argument, string key, string value)
        {
            // Given a custom field whose key or value carries a comma or a double quote - the
            // characters that would otherwise break a row apart.
            var result = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv", "--custom-field", argument], TestContext.Current.CancellationToken);

            // Then a standard CSV reader recovers both whole, and the row still lines up with its
            // header.
            Assert.Equal(0, result.ExitCode);
            string[][] records = CsvOutput.Records(result.Output);
            Assert.Equal(records[0].Length, records[1].Length);
            Assert.Equal(key, records[0][^1]);
            Assert.Equal(value, records[1][^1]);
        }

        [Fact]
        public async Task Should_Recover_A_Device_Label_From_Csv_That_Carries_A_Comma()
        {
            // Given a device label carrying a comma and a double quote.
            const string label = "kitchen, \"the pi\"";

            // When a CSV run records it.
            var result = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv", "--device-id", label], TestContext.Current.CancellationToken);

            // Then it reads back whole and the row still lines up with its header.
            Assert.Equal(0, result.ExitCode);
            string[][] records = CsvOutput.Records(result.Output);
            Assert.Equal(records[0].Length, records[1].Length);
            Assert.Equal(label, CsvOutput.Field(records, "DeviceId"));
        }

        [Fact]
        public async Task Should_Write_An_Empty_Json_Device_Field_When_The_Label_Is_Empty()
        {
            // Given an empty device label, which is what --device-id "$DEVICE" sends when DEVICE is
            // unset. An empty label is not the same as giving no label at all.
            var csv = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv", "--device-id", ""], TestContext.Current.CancellationToken);
            var json = await GetCommandLineTestHost(StubServices()).RunAsync(["--json", "--device-id", ""], TestContext.Current.CancellationToken);

            // Then JSON carries the field, empty, rather than leaving it out as it does for no
            // label; CSV writes the same empty cell it writes for either.
            Assert.Equal(0, csv.ExitCode);
            Assert.Equal(0, json.ExitCode);
            Assert.Equal(string.Empty, CsvOutput.Field(CsvOutput.Records(csv.Output), "DeviceId"));
            using var document = JsonDocument.Parse(json.Output);
            Assert.True(document.RootElement.TryGetProperty("DeviceId", out JsonElement deviceId));
            Assert.Equal(string.Empty, deviceId.GetString());
        }

        [Fact]
        public async Task Should_Write_The_Custom_Columns_Once_For_A_Log_Of_Several_Runs()
        {
            // Given three runs collected into one CSV log, each carrying two custom fields.
            var result = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv", "--count", "3", "--custom-field", "site=home", "--custom-field", "plan=500M"], TestContext.Current.CancellationToken);

            // Then one header names the custom columns, and every row carries their values in the
            // same positions - the alignment a log collected over time depends on.
            Assert.Equal(0, result.ExitCode);
            string[][] records = CsvOutput.Records(result.Output);
            Assert.Equal(4, records.Length);
            Assert.Equal<string[]>(["site", "plan"], [.. records[0].TakeLast(2)]);
            foreach (string[] row in records.Skip(1))
            {
                Assert.Equal(records[0].Length, row.Length);
                Assert.Equal<string[]>(["home", "500M"], [.. row.TakeLast(2)]);
            }
        }

        [Fact]
        public async Task Should_Reject_A_Custom_Key_That_Spans_More_Than_One_Line()
        {
            // Given a speed tester that records the one call a run makes before measuring.
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When a custom field's key carries a line break. CSV writes a line break as a space to
            // keep one record per line, so such a key would name one column in CSV and a different
            // JSON property for the same pair.
            var result = await host.RunAsync(["--csv", "--custom-field", "si\nte=home"], TestContext.Current.CancellationToken);

            // Then the run stopped before it looked for a server, rather than recording one pair
            // under two names.
            Assert.Empty(serviceCalls);
            Assert.NotEqual(0, result.ExitCode);
            Assert.Contains("key=value", result.ErrorOutput);
        }
    }
}
