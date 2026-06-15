/* 
 * File:   newmain.c
 * Author: burha
 *
 * Created on April 18, 2026, 9:46 PM
 */

#include <stdio.h>
#include <stdlib.h>
#include <xc.h>
#include <stdint.h>
#include <pic16f877a.h>
// CONFIG (basic internal setup)
#pragma config FOSC = HS        // High-speed oscillator
#pragma config WDTE = OFF       // Watchdog Timer disabled
#pragma config PWRTE = ON
#pragma config BOREN = ON
#pragma config LVP = OFF
#pragma config CPD = OFF
#pragma config WRT = OFF
#pragma config CP = OFF

#define _XTAL_FREQ 20000000     // 20 MHz crystal (important for delay)
#define RX_BUFFER_SIZE 33

volatile char rx_buffer[RX_BUFFER_SIZE];
volatile uint8_t rx_index = 0;
volatile uint8_t command_ready = 0; 
uint16_t target_addr = 0x0400; // Your starting address, no need for volatile while the main loop changes this
volatile uint8_t jump= 0;
volatile uint8_t jumped = 0;
volatile uint8_t count = 0;
// --- Initialize UART ---
void UART_Init(void) {
    // 1. Configure Baud Rate
    SPBRG = 129;             // 9600 Baud Rate for 20MHz (High Baud Rate)
    TXSTA = 0x24;            // 00100100 BRGH = 1, TXEN = 1 (Transmit Enable, Asynchronous)
    RCSTA = 0x90;            // SPEN = 1, CREN = 1 (Serial Port Enable, Continuous Receive)
    
    RCIE = 1;   // Enable UART receive interrupt
    PEIE = 1;   // Peripheral interrupt enable
    GIE  = 1;   // Global interrupt enable
    // 2. Configure UART Pins (TRIS)
    TRISC6 = 1;              // RX (Receive) pin set as input
    TRISC7 = 1;              // TX (Transmit) pin set as input
}

// --- Transmit a single character ---
void UART_Write(char data) {
    while(!TRMT);            // Wait until the transmit shift register is empty
    TXREG = data;            // Load the data into the transmit register
}

// --- Transmit a string of characters ---
void UART_Write_Text(const char *text) {
    while(*text) {
        UART_Write(*text++); // Write each character in the string
    }

}

void jumpi ()
{
 if(jump == 1)
         {
          // GIE = 0;      // Disable interrupts
           UART_Write_Text("Jumping \n");
           jumped = 1; 
           asm("goto 0x0400");
         }
}

void __interrupt() ISR(void)
{
    
    if (RCIF)   // UART Receive Interrupt Flag
    {
        char data = RCREG;
        RCREG = 0; 
        // Handle overrun error
        if (OERR) {
            CREN = 0;
            CREN = 1;
        }
        
        if (data == ';')
        {
           count += 1; 
                if (count == 2)
                {
                command_ready = 1;
                jump = 1;
                return;
                }
        }
        
        if ( rx_index == 31)
        {
            rx_buffer[rx_index] = data;   // Null terminate, whats the use lol? GPT you 
            command_ready = 1;           // SET FLAG
           // rx_index = 0;                // Reset for next command
           // UART_Write_Text("IN ISR \n");
        }
        else if (rx_index < RX_BUFFER_SIZE - 1)
        {
            rx_buffer[rx_index] = data;
            rx_index = rx_index+1;  
        }
        // End condition (example: newline '\n')
       
    }
     if (jumped == 1)
        {
           // UART_Write_Text("IN ISR...");
            asm("goto 0x0404");
        }
}

uint16_t flash_read(uint16_t addr)
{
    EEADR = addr & 0xFF;
    EEADRH = addr >> 8;

    EEPGD = 1;
    RD = 1;
    asm("nop");
    asm("nop");

    return (((uint16_t)EEDATH) << 8) | EEDATA;
}

void flash_latch_write(uint16_t addr, uint16_t data[4])
{
    GIE = 0;
    for (int i = 0; i < 4; i++)
    {
    EEADR = addr + i;
    EEADRH = addr + i  >> 8;

    EEDATA = data[i] & 0xFF;
    EEDATH = (data[i] >> 8) & 0x3F;

    EEPGD = 1;
    WREN = 1;

    EECON2 = 0x55;
    EECON2 = 0xAA;
    WR = 1;
    }
    asm("nop");
    asm("nop");
    GIE = 1;
}
void FlashWriteWord(uint16_t addr, uint16_t data)
{
    uint16_t base = addr & 0xFFFC;
    uint16_t words[4];
    uint8_t i;

    for(i=0;i<4;i++)
       words[i] = flash_read(base+i);
       // words[i] = data; 
    words[addr & 0x0003] = data; // removing the 3FFF wouldnt effect the stuff
    flash_latch_write(base, words);
    WREN = 0;
}
void main(void) 
{
    
   // FlashWriteWord(0x0001, 0x1234);
   // FlashWriteWord(0x0002, 0x2FFB);
   // FlashWriteWord(0x002A, 0x1234);
    UART_Init();             // Initialize the UART module
    //UART_Write_Text("1234");
    TRISBbits.TRISB1 = 0;   // RB0 as output
    PORTBbits.RB1 = 1;
    UART_Write_Text("Bootloader");
     __delay_ms(2000);
    UART_Write_Text("g");
    while(1)
    {
      
        if(command_ready)
        
    {
   UART_Write_Text("s");        
    GIE = 0; // Disable interrupts while writing to Flash
   
    // We process the buffer 2 bytes at a time
    // We stop at rx_index-1 to ensure we don't read the 'e' terminator as data
    uint8_t full_blocks = (rx_index+1) / 8;
    uint8_t remainder   = (rx_index+1) % 8;
    if (remainder != 0)
    {
    UART_Write_Text("Remainder Found");
    }
    uint8_t buf_index = 0;
// --- Process full 8-byte blocks (4 words) ---
for(uint8_t b = 0; b < full_blocks; b++)
{
    uint16_t words[4];

    for(uint8_t w = 0; w < 4; w++)
    {
        // Combine 2 bytes ? 1 word (LSB first)
        words[w] = (uint16_t)rx_buffer[buf_index];
        words[w] |= ((uint16_t)rx_buffer[buf_index + 1] << 8);

        buf_index += 2;
    }

    flash_latch_write(target_addr,words);
    target_addr += 4;
    UART_Write_Text("Full Block\n");
}
    while(remainder >= 2)
{
    uint16_t word;

    word = (uint16_t)rx_buffer[buf_index ];
    word |= ((uint16_t)rx_buffer[buf_index + 1 ] << 8);

    FlashWriteWord(target_addr, word);

    target_addr++;
    buf_index += 2;
    remainder -= 2;
    UART_Write_Text("One Word!\n");
}

    UART_Write_Text("Done!\n");
    
    // Cleanup
    command_ready = 0;
    rx_index = 0; // Reset index for next transmission
    GIE = 1;      // Re-enable interrupts
    UART_Write_Text("g");       
 }
        else
        {
         UART_Write_Text("Waitin \n");
         __delay_ms(2000);
         if(command_ready == 0)
         {
         jumpi(); 
         }
         
        }
    }
}
