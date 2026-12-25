module JuryVote.Core.Codes

open System
open System.Security.Cryptography

/// No 0/O, 1/I to avoid confusion when typing a code.
[<Literal>]
let Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ"

[<Literal>]
let PairingCodeLength = 8

/// 64 URL-safe characters: 6 bit per character.
[<Literal>]
let AccessCodeAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_"

/// After this, a code can't be redeemed or picked up any more (the device cookie has expired by then, too).
let PairingCodeLifetime = TimeSpan.FromHours 24.0

/// Upper-cases and strips separators users may type ("abcd-efgh" → "ABCDEFGH").
let normalize (input: string) =
    if isNull input then
        ""
    else
        input.ToUpperInvariant() |> String.filter (fun ch -> not (Char.IsWhiteSpace ch) && ch <> '-')

type RandomCodeGenerator() =
    interface ICodeGenerator with
        member _.PairingCode() =
            RandomNumberGenerator.GetString(Alphabet.AsSpan(), PairingCodeLength)

        member _.DeviceId() =
            Convert.ToHexString(RandomNumberGenerator.GetBytes 16)

        /// 22 URL-safe characters = 132 bit.
        member _.AccessCode() =
            RandomNumberGenerator.GetString(AccessCodeAlphabet.AsSpan(), 22)
