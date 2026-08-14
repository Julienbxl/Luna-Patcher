# Amazon Luna Patcher

A small Windows utility that patches the Amazon Luna Android TV application to improve streaming latency on compatible devices.

## What does it do?

The patch modifies how Luna selects video codecs, allowing compatible low-latency codecs to be used.

The result can significantly reduce controller/input latency when using Amazon Luna on certain Android TV devices. Without it, the current state of the app is unplayable on Mediatek based devices.

## Compatibility

The patch has been tested on:

- Google TV Streamer
- MediaTek-based Android TV devices

Compatibility with other Android TV hardware may vary.

## Requirements

- Windows 10 or Windows 11
- An Amazon Luna APK
- A compatible Android TV device

## Important

This tool does **not** include the Amazon Luna application.

You must provide the APK yourself.

The patched APK must be installed manually on your Android TV device.

Find the step-by-step instructions at https://youtu.be/mddyKhwRRps

## Download

The latest version is available under **Releases**.

## Disclaimer

This is an unofficial community project and is not affiliated with or endorsed by Amazon.

Amazon Luna and related trademarks are property of their respective owners.

## Credits

This project is based on research and a patch originally published by the Reddit user **mocelet**.

Original patch:

https://gist.github.com/mocelet/50d2f8ed391724b8f67a1478992fccea
