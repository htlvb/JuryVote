module JuryVote.Core.Codes

open System
open System.Security.Cryptography

/// 64 URL-safe characters: 6 bit per character.
[<Literal>]
let AccessCodeAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_"

type RandomCodeGenerator() =
    interface ICodeGenerator with
        /// 22 URL-safe characters = 132 bit.
        member _.AccessCode() =
            RandomNumberGenerator.GetString(AccessCodeAlphabet.AsSpan(), 22)
