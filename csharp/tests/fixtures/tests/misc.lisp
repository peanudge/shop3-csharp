;;; Domain and problems of shop3/tests/misc.lisp (Task 20), taken out of the
;;; TEST-BACKTRACK-DOMAIN, TEST-BACKTRACK-PROBLEM and TEST-BAD-BACKTRACK-PROBLEM fixtures
;;; (SHOP2 ticket 261: no backtracking into the else branch of an if-then-else axiom).
;;; The (eval (error '%bad-backtrack-cond)) branch is never reached, which is the point of the
;;; test. Left out: the FIND-PLANS-STACK variants, the direct FIND-SATISFIERS / QUERY checks,
;;; and the "No such problem" error test (CHECK-STACK-OVERFLOW-FIX).
(in-package :shop-user)

(define-condition %bad-backtrack-cond (error)
  ()
  (:report (lambda (c s)
             (declare (ignorable c))
             (format s "Encountered bad backtrack condition in SHOP3."))))

(defdomain (test-backtrack :redefine-ok t)
    ((:method (example-with-backtrack ?x)
       ((foo ?x)
        (bar ?_y))
       ())
     (:- (= ?x ?x)
         ())
     (:- (foo ?x)
         ((= ?x 2)
          (eval (eql ?x 2)))
         ((eval (error '%bad-backtrack-cond))))))

(make-problem '(check-bad-backtrack-domain :redefine-ok t) 'test-backtrack
              '((bar 22))
              '(example-with-backtrack 2))

(make-problem 'bad-backtrack-problem 'test-backtrack
              nil
              '(example-with-backtrack 2))
