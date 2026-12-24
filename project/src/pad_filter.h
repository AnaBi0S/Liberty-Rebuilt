#pragma once

// Call before SDL starts: the call discards the events that wait in the queue of SDL.
void InstallPadFilter();
