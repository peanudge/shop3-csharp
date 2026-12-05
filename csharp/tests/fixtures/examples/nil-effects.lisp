(in-package :shop-user)
;;; NIL entries in effect lists. In the :mixed state (common/state-utils.lisp:244-273) an atom is stored as its REST
;;; under its FIRST, so the atom NIL is stored as (NIL): adding NIL makes the goal (nil) true, deleting NIL or (nil)
;;; removes it, and undoing the add removes it. (A NIL delete with nothing stored is a no-op.)

(defdomain nil-eff
  ((:operator (!add-nil) () () ((p) nil))
   (:operator (!set ?l) ((assign ?l nil)) () (?l))
   (:operator (!del-nil) () (nil) ((q)))
   (:operator (!chk) ((p) (q)) () ())
   (:operator (!has-nil) ((nil)) () ())
   (:operator (!no-nil) ((not (nil))) () ())
   (:operator (!impossible) ((never)) () ())
   ;; the first method adds NIL and then fails: backtracking must undo the add for the second to apply
   (:method (try) () ((!add-nil) (!impossible)))
   (:method (try) () ((!no-nil)))))

(defproblem p-add nil-eff () ((!add-nil) (!del-nil) (!chk)))
(defproblem p-set nil-eff () ((!set ?x) (!del-nil)))
(defproblem p-has-none nil-eff () ((!has-nil)))
(defproblem p-has-added nil-eff () ((!add-nil) (!has-nil)))
(defproblem p-has-deleted nil-eff () ((!add-nil) (!del-nil) (!has-nil)))
(defproblem p-no-added nil-eff () ((!add-nil) (!no-nil)))
(defproblem p-no-deleted nil-eff () ((!add-nil) (!del-nil) (!no-nil)))
(defproblem p-init nil-eff ((nil)) ((!has-nil) (!del-nil) (!no-nil)))
(defproblem p-undo nil-eff () ((try)))
