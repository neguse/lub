#include "tcs_fault.h"

TCS_FAULT_API const char *tcs_fault_name(TcsFault kind) {
  static const char *const names[] = {
#define TCS_FAULT_NAME(id, name, message) name,
      TCS_FAULTS(TCS_FAULT_NAME)
#undef TCS_FAULT_NAME
  };
  return names[kind];
}

TCS_FAULT_API const char *tcs_fault_message(TcsFault kind) {
  static const char *const messages[] = {
#define TCS_FAULT_MESSAGE(id, name, message) message,
      TCS_FAULTS(TCS_FAULT_MESSAGE)
#undef TCS_FAULT_MESSAGE
  };
  return messages[kind];
}
