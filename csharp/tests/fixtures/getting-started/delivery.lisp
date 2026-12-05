;;; Getting started example: a robot delivers packages between rooms.
;;; Run: scripts/lisp/plan.sh docs/getting-started/delivery.lisp

(in-package :shop-user)

(defdomain delivery
  (
   ;; ---- Operators: primitive actions (names start with !) ----
   ;; (:operator HEAD PRECONDITIONS DELETE-LIST ADD-LIST [COST])

   (:operator (!move ?robot ?from ?to)
              ((at ?robot ?from) (connected ?from ?to))
              ((at ?robot ?from))
              ((at ?robot ?to)))

   (:operator (!pick-up ?robot ?pkg ?room)
              ((at ?robot ?room) (at ?pkg ?room) (hand-empty ?robot))
              ((at ?pkg ?room) (hand-empty ?robot))
              ((holding ?robot ?pkg)))

   (:operator (!drop ?robot ?pkg ?room)
              ((at ?robot ?room) (holding ?robot ?pkg))
              ((holding ?robot ?pkg))
              ((at ?pkg ?room) (hand-empty ?robot)))

   ;; ---- Methods: how to break a task into subtasks ----
   ;; (:method HEAD [name] PRECONDITIONS SUBTASKS [name] PRECONDITIONS SUBTASKS ...)
   ;; Branches are tried in order; the first whose preconditions hold is used.

   ;; Go somewhere.
   (:method (go-to ?robot ?to)
            already-there
            ((at ?robot ?to))
            ()
            one-step
            ((at ?robot ?from) (connected ?from ?to))
            ((!move ?robot ?from ?to))
            via-hall
            ((at ?robot ?from) (connected ?from hall) (connected hall ?to))
            ((!move ?robot ?from hall) (!move ?robot hall ?to)))

   ;; Deliver one package.
   (:method (deliver ?pkg ?to)
            ((at ?pkg ?from) (robot ?robot))
            ((go-to ?robot ?from)
             (!pick-up ?robot ?pkg ?from)
             (go-to ?robot ?to)
             (!drop ?robot ?pkg ?to)))

   ;; Deliver every package that has a destination, one at a time.
   (:method (deliver-all)
            next
            ((destination ?pkg ?to) (not (at ?pkg ?to)))
            ((deliver ?pkg ?to) (deliver-all))
            done
            ()
            ())))

(defproblem morning-mail delivery
  ;; Initial state
  ((robot r1) (at r1 hall) (hand-empty r1)
   (connected hall office) (connected office hall)
   (connected hall lab)    (connected lab hall)
   (connected hall kitchen) (connected kitchen hall)
   (at letter office) (destination letter lab)
   (at parcel kitchen) (destination parcel office))
  ;; Task to accomplish
  ((deliver-all)))
