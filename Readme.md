# PIC16F877A UART Bootloader (First Draft)

A simple UART bootloader system for the PIC16F877A developed as a learning project. The system consists of:

* A **PIC16F877A bootloader firmware**
* A **C# WPF desktop application** for flashing firmware over UART

The bootloader receives Intel HEX records over UART, programs flash memory, and transfers execution to a user application located at a fixed memory offset.

> **Status:** First working prototype / experimental draft

---

## System Overview

This project is split into two components:

### 1. Microcontroller Bootloader (PIC16F877A)

* Receives firmware over UART
* Parses Intel HEX format
* Programs internal flash memory
* Manages jump to application code

### 2. PC Host Tool (C# WPF Application)

* Provides GUI for firmware upload
* Sends Intel HEX files over serial (UART)
* Controls transfer session
* Sends bootloader commands (including execution trigger)

---

## Features

### Bootloader (Embedded)

* UART-based firmware upload
* Intel HEX parsing
* Flash programming support
* Fixed application memory offset execution
* Manual application launch command

### Host Tool (C# WPF)

* Modern GUI interface
* Serial port selection
* HEX file loader
* Firmware upload progress (basic)
* Sends bootloader control commands

---

## Memory Layout

| Region      | Address Range      |
| ----------- | ------------------ |
| Bootloader  | 0x0000 – 0x03FF    |
| Application | 0x0400 – end flash |

The application must be compiled and linked to start from `0x0400`.

---

## Boot Behavior

On reset, the microcontroller always starts in the bootloader.

Unlike production bootloaders, this implementation does **not automatically jump to the application**.

Instead, it waits for a manual trigger from the host PC.

### Application Start Command

To transfer execution to the application, the host must send:

```
;
```

Upon receiving this character, the bootloader jumps to the application entry point (`0x0400`).

---

## Firmware Update Flow

1. Device reset → bootloader starts
2. Open C# WPF tool and select COM port
3. Load Intel HEX file
4. Send firmware over UART
5. Bootloader programs flash memory
6. Send `;` from host tool
7. Bootloader jumps to application

---

## Known Limitations (First Draft)

### 1. Manual Application Launch Required

The application does not start automatically after reset.

Execution only transfers to the application after receiving the `;` command from the host.

This is intentional for debugging and controlled testing.

---

### 2. No Interrupt Vector Relocation / Nesting

Interrupt vectors are not relocated or fully handled between bootloader and application.

Applications using interrupts may require modifications to behave correctly.

---

### 3. Minimal Communication Protocol

The current UART protocol is intentionally simple and lacks:

* Packet framing
* CRC / checksum validation
* Robust EOF detection
* Error recovery mechanisms

---

### 4. Host Tool is Basic

The C# WPF application is a first version and may not include:

* Advanced error handling
* Retry mechanisms
* Firmware validation before flashing

---

## Host Tool (C# WPF)

The desktop application is built using:

* C#
* WPF (.NET)

It provides a simple GUI to:

* Select serial port (COM)
* Load `.hex` firmware file
* Send firmware to device
* Send boot command (`;`) to start application

### Typical UI Flow

1. Select COM port
2. Connect to device
3. Load HEX file
4. Click "Flash"
5. Wait for completion
6. Click "Start Application"

---

## Building

### Bootloader

* MPLAB X IDE
* XC8 Compiler
* PIC16F877A

### Host Tool

* Visual Studio (or Rider)
* .NET (WPF Desktop Application)

---

## Future Improvements

### Bootloader

* Automatic jump to application after timeout
* Proper interrupt vector relocation
* Interrupt-safe bootloader architecture
* CRC/checksum verification
* Proper Intel HEX EOF handling (`:00000001FF`)
* GPIO/button boot mode selection
* More robust UART protocol framing

### Host Tool (C# WPF)

* Progress bar with accurate byte tracking
* Auto-detect COM ports
* Firmware verification before upload
* Retry on failed packets
* Better logging console
* Optional “auto-start after flash”

---

## Disclaimer

This project is an experimental learning implementation combining embedded firmware and a desktop flashing tool. It is not production-ready and should not be used in safety-critical systems.
