// Shared between ADM (.NET 10) and the KeePass plugin (.NET Framework 4.8):
// keep this file free of newer APIs.
#nullable enable
using System;
using System.Collections.Generic;
using System.Text;

namespace Adm.Core.KeePass
{
    /// <summary>
    /// Line protocol spoken over a named pipe between ADM and the AdmKeePassBridge plugin
    /// loaded inside KeePass. KeePass keeps the master password; ADM only ever receives
    /// the PSM entry it asks for. Fields are base64 so no escaping is needed.
    /// <para>Requests: <c>GET &lt;uuidHex&gt; [@base] [lang]</c>, <c>SELECT [@base] [lang]</c>, <c>LIST [@base] [lang]</c>, <c>PING</c>; lang is "fr" or "en".</para>
    /// <para>
    /// <c>@base</c> is "@" + base64 of a .kdbx path: the plugin opens that base (KeePass asks its master
    /// password) and answers from it. Older plugins ignore it and use the open databases.
    /// </para>
    /// <para>Responses: <c>OK &lt;user&gt; &lt;password&gt; &lt;uuidHex&gt; &lt;path&gt;</c>, <c>LIST &lt;payload&gt;</c>, <c>ERR &lt;message&gt;</c>, <c>PONG</c>.</para>
    /// <para>
    /// LIST gives the tree of the open databases, never a password: one record per line, fields
    /// base64 and separated by spaces: <c>G id parentId name</c> (parentId empty for a database)
    /// and <c>E uuidHex groupId title userName</c>.
    /// </para>
    /// </summary>
    public static class BridgeProtocol
    {
        public const string Get = "GET";
        public const string Select = "SELECT";
        public const string List = "LIST";
        public const string Ping = "PING";
        public const string GroupRecord = "G";
        public const string EntryRecord = "E";
        public const string Ok = "OK";
        public const string Error = "ERR";
        public const string Pong = "PONG";

        /// <summary>The user cancelled in KeePass (master password, entry list): ADM stops silently.</summary>
        public const string Cancelled = "CANCEL";

        /// <summary>"@" + base64 path: the base a request is about.</summary>
        public static string DatabaseToken(string path) => "@" + Encode(path);

        /// <summary>The .kdbx path of a request ("@..." token), or null.</summary>
        public static string? DatabaseOf(string[] parts)
        {
            foreach (var part in parts)
            {
                if (part.Length > 1 && part[0] == '@')
                {
                    try
                    {
                        return Decode(part.Substring(1));
                    }
                    catch (FormatException)
                    {
                        return null;
                    }
                }
            }

            return null;
        }

        /// <summary>Language token at the end of a request ("fr" when absent or unknown).</summary>
        public static string LanguageOf(string[] parts) =>
            parts.Length > 1 && parts[parts.Length - 1] == "en" ? "en" : "fr";

        /// <summary>
        /// Pipe names are machine-wide, and Citrix servers host many users and sessions,
        /// so the name carries both the user and the session.
        /// </summary>
        public static string PipeName(string domain, string user, int sessionId) =>
            "ADM.KeePassBridge." + domain + "." + user + "." + sessionId;

        public static string Encode(string value) =>
            Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? string.Empty));

        public static string Decode(string value) =>
            Encoding.UTF8.GetString(Convert.FromBase64String(value));

        public static string OkResponse(string user, string password, string uuidHex, string path) =>
            Ok + " " + Encode(user) + " " + Encode(password) + " " + uuidHex + " " + Encode(path);

        public static string ErrorResponse(string message) => Error + " " + Encode(message);

        public static string ListResponse(IEnumerable<string[]> records)
        {
            var text = new StringBuilder();
            foreach (var record in records)
            {
                text.Append(string.Join(" ", Array.ConvertAll(record, Encode))).Append('\n');
            }

            return List + " " + Encode(text.ToString());
        }

        /// <summary>Records of a LIST payload, fields decoded.</summary>
        public static List<string[]> DecodeList(string payload)
        {
            var records = new List<string[]>();
            foreach (var line in Decode(payload).Split('\n'))
            {
                if (line.Length > 0)
                {
                    records.Add(Array.ConvertAll(line.Split(' '), Decode));
                }
            }

            return records;
        }
    }
}
