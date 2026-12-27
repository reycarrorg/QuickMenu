#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <pdh.h>
#include <cstddef>
using Item = PDH_FMT_COUNTERVALUE_ITEM_W;
static_assert(sizeof(Item)==24, "Counter size");
static_assert(offsetof(Item, szName)==0, "Name offset");
static_assert(offsetof(Item, FmtValue.CStatus)==8, "Status offset");
static_assert(offsetof(Item, FmtValue.doubleValue)==16, "Sample offset");
static_assert((PDH_FMT_DOUBLE | PDH_FMT_NOCAP100)==0x8200, "Format");
