namespace Fenix.Platform.Android

open System
open Android.OS
open Fenix.Platform

type AndroidDispatcher() =
    let handler = new Handler(Looper.MainLooper)

    interface IDispatcher with
        member _.CheckAccess() = Looper.MyLooper() = Looper.MainLooper

        member _.Post action = handler.Post(Action action) |> ignore
