/*
 * inject.c - tiny raw 802.11 frame injector for monitor-mode interfaces.
 *
 * Used as the static fallback at /opt/wifitool/inject by agent.py when Python
 * AF_PACKET injection fails. Compatible subset of the PoC injector CLI:
 *
 *   inject --if IFACE --to MAC --hex FRAME.hex [--count N] [--gap-ms N] [--rate-500k N]
 *
 * The hex file contains one 802.11 frame starting at Frame Control (no FCS,
 * no radiotap). The radiotap TX header is prepended here.
 */
#define _GNU_SOURCE
#include <arpa/inet.h>
#include <ctype.h>
#include <errno.h>
#include <linux/if_ether.h>
#include <linux/if_packet.h>
#include <net/if.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/ioctl.h>
#include <sys/socket.h>
#include <sys/time.h>
#include <unistd.h>

#define MAX_FRAME 4096

static int parse_mac(const char *s, uint8_t out[6])
{
    unsigned v[6];
    if (sscanf(s, "%x:%x:%x:%x:%x:%x", &v[0], &v[1], &v[2], &v[3], &v[4], &v[5]) != 6)
        return -1;
    for (int i = 0; i < 6; i++) {
        if (v[i] > 255) return -1;
        out[i] = (uint8_t)v[i];
    }
    return 0;
}

static int read_hex(const char *path, uint8_t *out, int max)
{
    FILE *f = fopen(path, "r");
    if (!f) return -1;
    int n = 0, hi = -1, c;
    while ((c = fgetc(f)) != EOF) {
        if (c == '#') {
            while ((c = fgetc(f)) != EOF && c != '\n') {}
            continue;
        }
        if (isspace(c)) continue;
        if (!isxdigit(c)) { fclose(f); return -2; }
        int d = isdigit(c) ? c - '0' : (tolower(c) - 'a' + 10);
        if (hi < 0) {
            hi = d;
        } else {
            if (n >= max) { fclose(f); return -3; }
            out[n++] = (uint8_t)((hi << 4) | d);
            hi = -1;
        }
    }
    fclose(f);
    return hi >= 0 ? -2 : n;
}

int main(int argc, char **argv)
{
    const char *ifn = NULL, *to = NULL, *hexf = NULL;
    int count = 1, gap_ms = 20, rate = 2;
    for (int i = 1; i < argc; i++) {
        if (!strcmp(argv[i], "--if") && i + 1 < argc) ifn = argv[++i];
        else if (!strcmp(argv[i], "--to") && i + 1 < argc) to = argv[++i];
        else if (!strcmp(argv[i], "--hex") && i + 1 < argc) hexf = argv[++i];
        else if (!strcmp(argv[i], "--count") && i + 1 < argc) count = atoi(argv[++i]);
        else if (!strcmp(argv[i], "--gap-ms") && i + 1 < argc) gap_ms = atoi(argv[++i]);
        else if (!strcmp(argv[i], "--rate-500k") && i + 1 < argc) rate = atoi(argv[++i]);
        else {
            fprintf(stderr, "unknown or incomplete option: %s\n", argv[i]);
            return 2;
        }
    }
    if (!ifn || !to || !hexf) {
        fprintf(stderr, "usage: inject --if IFACE --to MAC --hex FRAME.hex [--count N] [--gap-ms N] [--rate-500k N]\n");
        return 2;
    }
    if (count < 1 || count > 4096 || gap_ms < 1 || rate < 2 || rate > 108) {
        fprintf(stderr, "invalid count/gap/rate\n");
        return 2;
    }
    uint8_t to_mac[6];
    if (parse_mac(to, to_mac) != 0) {
        fprintf(stderr, "invalid --to MAC: %s\n", to);
        return 2;
    }
    uint8_t frame[MAX_FRAME];
    int flen = read_hex(hexf, frame, sizeof(frame));
    if (flen < 10) {
        fprintf(stderr, "cannot read frame from %s (%d)\n", hexf, flen);
        return 2;
    }
    if (frame[4] & 1) {
        fprintf(stderr, "refusing group-addressed destination\n");
        return 2;
    }
    if (memcmp(frame + 4, to_mac, 6) != 0) {
        fprintf(stderr, "frame Address 1 does not match --to\n");
        return 2;
    }

    int s = socket(AF_PACKET, SOCK_RAW, htons(ETH_P_ALL));
    if (s < 0) { perror("socket"); return 1; }
    struct ifreq ifr;
    memset(&ifr, 0, sizeof(ifr));
    snprintf(ifr.ifr_name, sizeof(ifr.ifr_name), "%s", ifn);
    if (ioctl(s, SIOCGIFINDEX, &ifr) < 0) { perror("interface"); close(s); return 1; }
    struct sockaddr_ll sll;
    memset(&sll, 0, sizeof(sll));
    sll.sll_family = AF_PACKET;
    sll.sll_ifindex = ifr.ifr_ifindex;
    sll.sll_protocol = htons(ETH_P_ALL);
    if (bind(s, (struct sockaddr *)&sll, sizeof(sll)) < 0) { perror("bind"); close(s); return 1; }

    /* radiotap: rate (bit 2), TX flags (bit 15), data retries (bit 17) */
    uint8_t pkt[13 + MAX_FRAME];
    uint8_t rt[13] = {0, 0, 13, 0, 0x04, 0x80, 0x02, 0x00, (uint8_t)rate, 0, 0, 0, 0};
    memcpy(pkt, rt, sizeof(rt));
    memcpy(pkt + sizeof(rt), frame, (size_t)flen);
    int total = (int)sizeof(rt) + flen;
    int sent = 0;
    for (int i = 0; i < count; i++) {
        ssize_t w = send(s, pkt, (size_t)total, 0);
        if (w != total) { perror("send"); break; }
        sent++;
        struct timeval tv;
        tv.tv_sec = gap_ms / 1000;
        tv.tv_usec = (gap_ms % 1000) * 1000;
        select(0, NULL, NULL, NULL, &tv);
    }
    printf("sent %d\n", sent);
    close(s);
    return sent == count ? 0 : 1;
}
