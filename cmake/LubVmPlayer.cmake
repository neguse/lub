# Settings for the executable of a player on the web: that of lub, a game made with tcs c, and a player of one's own (find_package(lub)).
# Output is <dir>/lub.{js,wasm}.
function(lub_vm_player_link_options target dir)
  # Also called from outside projects, so check EMSCRIPTEN rather than lub's variable (LUB_WASM)
  if(NOT EMSCRIPTEN)
    return()
  endif()
  set_target_properties(${target} PROPERTIES SUFFIX ".js" OUTPUT_NAME lub
    RUNTIME_OUTPUT_DIRECTORY "${dir}")
  # SHELL: groups a multi-token flag into one so that CMake does not split it or drop it as a duplicate.
  target_link_options(${target} PRIVATE
    --use-port=emdawnwebgpu
    # Saves under save/<name>/ (src/api_io.c) are synced to IndexedDB
    -lidbfs.js
    -sALLOW_MEMORY_GROWTH=1
    -sASSERTIONS=1
    -sSTACK_SIZE=1048576
    # ENV: the player page (web/player/main.ts) sets the variables of its message setFiles in preRun.
    # HEAPU8, _malloc, _free: the page copies a --control line into lub's heap (a line may be longer than the stack)
    "SHELL:-sEXPORTED_RUNTIME_METHODS=['FS','ccall','UTF8ToString','ENV','HEAPU8']"
    "SHELL:-sEXPORTED_FUNCTIONS=['_main','_malloc','_free']"
  )
endfunction()
